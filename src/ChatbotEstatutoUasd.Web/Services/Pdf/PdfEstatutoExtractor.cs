using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using ChatbotEstatutoUasd.Web.Models;

namespace ChatbotEstatutoUasd.Web.Services.Pdf;

/// <summary>
/// Lector PDF 1.4 implementado en C# puro (sin dependencias externas) para extraer
/// texto con codificación Unicode precisa desde el PDF oficial del Estatuto Orgánico de la UASD.
/// Soporta objetos top-level, streams FlateDecode (ZLibStream), fuentes Type0/Identity-H y Type1
/// con mapas /ToUnicode (beginbfchar y beginbfrange), Form XObjects y bloques BT..ET.
/// </summary>
public sealed partial class PdfEstatutoExtractor
{
    private static readonly Encoding WinAnsi = CodePagesEncodingProvider.Instance.GetEncoding(1252)
                                               ?? Encoding.Latin1;

    static PdfEstatutoExtractor()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    }

    private sealed record PdfObjectEntry(
        int Id,
        string DictionaryText,
        int StreamStart,
        int StreamLength);

    private sealed class ToUnicodeMap
    {
        public int CodeByteLength { get; set; } = 2;
        public Dictionary<int, string> CharMap { get; } = [];
        public bool HasEntries => CharMap.Count > 0;
    }

    /// <summary>
    /// Extrae el texto de cada página del archivo PDF en orden de lectura.
    /// </summary>
    public IReadOnlyList<PaginaExtraida> ExtraerPaginas(string pdfPath)
    {
        if (!File.Exists(pdfPath))
        {
            throw new FileNotFoundException("No se encontró el archivo PDF del Estatuto Orgánico.", pdfPath);
        }

        byte[] pdfBytes = File.ReadAllBytes(pdfPath);
        string latin = Encoding.Latin1.GetString(pdfBytes);

        Dictionary<int, PdfObjectEntry> objects = IndexarObjetos(pdfBytes, latin);
        int pagesRootId = ObtenerPagesRootId(objects);
        List<int> pageIds = [];
        RecolectarPaginasEnOrden(pagesRootId, objects, pageIds);

        Dictionary<int, ToUnicodeMap> fontCmapCache = [];
        List<PaginaExtraida> resultado = new(pageIds.Count);

        for (int i = 0; i < pageIds.Count; i++)
        {
            int pageId = pageIds[i];
            if (!objects.TryGetValue(pageId, out PdfObjectEntry? pageObj))
            {
                continue;
            }

            string textoPagina = ExtraerTextoDeObjetoPagina(pageObj, objects, pdfBytes, fontCmapCache);
            resultado.Add(new PaginaExtraida(i + 1, textoPagina));
        }

        return resultado;
    }

    private static Dictionary<int, PdfObjectEntry> IndexarObjetos(byte[] pdfBytes, string latin)
    {
        Dictionary<int, PdfObjectEntry> result = [];
        MatchCollection matches = ObjHeaderRegex().Matches(latin);

        for (int i = 0; i < matches.Count; i++)
        {
            Match m = matches[i];
            int id = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
            int bodyStart = m.Index + m.Length;
            int endObjIdx = latin.IndexOf("endobj", bodyStart, StringComparison.Ordinal);
            if (endObjIdx < 0)
            {
                continue;
            }

            string rawBody = latin[bodyStart..endObjIdx];
            Match streamMatch = StreamStartRegex().Match(rawBody);
            if (streamMatch.Success)
            {
                string dictPart = rawBody[..streamMatch.Index];
                int streamAbsStart = bodyStart + streamMatch.Index + streamMatch.Length;
                int endStreamAbs = latin.IndexOf("endstream", streamAbsStart, StringComparison.Ordinal);
                if (endStreamAbs >= streamAbsStart && endStreamAbs <= endObjIdx)
                {
                    int len = endStreamAbs - streamAbsStart;
                    while (len > 0 && (pdfBytes[streamAbsStart + len - 1] is 10 or 13))
                    {
                        len--;
                    }

                    result[id] = new PdfObjectEntry(id, dictPart, streamAbsStart, len);
                    continue;
                }
            }

            result[id] = new PdfObjectEntry(id, rawBody, -1, 0);
        }

        return result;
    }

    private static int ObtenerPagesRootId(Dictionary<int, PdfObjectEntry> objects)
    {
        foreach (PdfObjectEntry entry in objects.Values)
        {
            if (entry.DictionaryText.Contains("/Type/Catalog", StringComparison.Ordinal) ||
                entry.DictionaryText.Contains("/Type /Catalog", StringComparison.Ordinal))
            {
                Match m = PagesRefRegex().Match(entry.DictionaryText);
                if (m.Success)
                {
                    return int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
                }
            }
        }

        throw new InvalidOperationException("No se encontró el catálogo /Pages dentro del PDF.");
    }

    private static void RecolectarPaginasEnOrden(
        int nodeId,
        Dictionary<int, PdfObjectEntry> objects,
        List<int> pageIds)
    {
        if (!objects.TryGetValue(nodeId, out PdfObjectEntry? node))
        {
            return;
        }

        if (IsPageObject(node.DictionaryText))
        {
            pageIds.Add(nodeId);
            return;
        }

        Match kidsMatch = KidsArrayRegex().Match(node.DictionaryText);
        if (!kidsMatch.Success)
        {
            return;
        }

        foreach (Match refMatch in ObjRefRegex().Matches(kidsMatch.Groups[1].Value))
        {
            int childId = int.Parse(refMatch.Groups[1].Value, CultureInfo.InvariantCulture);
            RecolectarPaginasEnOrden(childId, objects, pageIds);
        }
    }

    private static bool IsPageObject(string dict) =>
        Regex.IsMatch(dict, @"/Type\s*/Page(?![sA-Za-z])");

    private string ExtraerTextoDeObjetoPagina(
        PdfObjectEntry pageObj,
        Dictionary<int, PdfObjectEntry> objects,
        byte[] pdfBytes,
        Dictionary<int, ToUnicodeMap> fontCmapCache)
    {
        Dictionary<string, ToUnicodeMap> fonts = ResolverFuentes(pageObj.DictionaryText, objects, pdfBytes, fontCmapCache);
        List<int> contentIds = ResolverListaReferencias(pageObj.DictionaryText, "Contents");

        StringBuilder sb = new();
        foreach (int cid in contentIds)
        {
            if (!objects.TryGetValue(cid, out PdfObjectEntry? contentObj) || contentObj.StreamStart < 0)
            {
                continue;
            }

            string streamText = DescomprimirStreamComoLatin1(contentObj, pdfBytes);
            if (!string.IsNullOrEmpty(streamText))
            {
                ExtraerTextoDeContentStream(streamText, fonts, sb);
                sb.Append('\n');
            }
        }

        // También inspeccionamos Form XObjects por si contienen texto institucional adicional
        Dictionary<string, int> xObjects = ResolverMapaReferencias(pageObj.DictionaryText, "XObject");
        foreach (int xObjId in xObjects.Values)
        {
            if (!objects.TryGetValue(xObjId, out PdfObjectEntry? xObj) || xObj.StreamStart < 0)
            {
                continue;
            }

            if (!xObj.DictionaryText.Contains("/Subtype/Form", StringComparison.Ordinal) &&
                !xObj.DictionaryText.Contains("/Subtype /Form", StringComparison.Ordinal))
            {
                continue;
            }

            Dictionary<string, ToUnicodeMap> formFonts =
                ResolverFuentes(xObj.DictionaryText, objects, pdfBytes, fontCmapCache);
            foreach (var kv in fonts)
            {
                formFonts.TryAdd(kv.Key, kv.Value);
            }

            string formStream = DescomprimirStreamComoLatin1(xObj, pdfBytes);
            if (!string.IsNullOrEmpty(formStream) && formStream.Contains("BT", StringComparison.Ordinal))
            {
                ExtraerTextoDeContentStream(formStream, formFonts, sb);
                sb.Append('\n');
            }
        }

        return sb.ToString();
    }

    private static Dictionary<string, ToUnicodeMap> ResolverFuentes(
        string dictText,
        Dictionary<int, PdfObjectEntry> objects,
        byte[] pdfBytes,
        Dictionary<int, ToUnicodeMap> fontCmapCache)
    {
        Dictionary<string, ToUnicodeMap> result = [];
        Dictionary<string, int> fontRefs = ResolverMapaReferencias(dictText, "Font");

        foreach (var (alias, fontObjId) in fontRefs)
        {
            if (!fontCmapCache.TryGetValue(fontObjId, out ToUnicodeMap? cmap))
            {
                cmap = CargarCmapDeFuente(fontObjId, objects, pdfBytes);
                fontCmapCache[fontObjId] = cmap;
            }

            result[alias] = cmap;
        }

        return result;
    }

    private static ToUnicodeMap CargarCmapDeFuente(
        int fontObjId,
        Dictionary<int, PdfObjectEntry> objects,
        byte[] pdfBytes)
    {
        ToUnicodeMap map = new();
        if (!objects.TryGetValue(fontObjId, out PdfObjectEntry? fontObj))
        {
            return map;
        }

        // Type1 suele usar códigos de 1 byte; Type0 Identity-H suele usar códigos de 2 bytes.
        if (fontObj.DictionaryText.Contains("/Subtype/Type1", StringComparison.Ordinal) ||
            fontObj.DictionaryText.Contains("/Subtype /Type1", StringComparison.Ordinal))
        {
            map.CodeByteLength = 1;
        }

        Match toUnicodeMatch = ToUnicodeRefRegex().Match(fontObj.DictionaryText);
        if (!toUnicodeMatch.Success)
        {
            return map;
        }

        int cmapObjId = int.Parse(toUnicodeMatch.Groups[1].Value, CultureInfo.InvariantCulture);
        if (!objects.TryGetValue(cmapObjId, out PdfObjectEntry? cmapObj) || cmapObj.StreamStart < 0)
        {
            return map;
        }

        string cmapText = DescomprimirStreamComoLatin1(cmapObj, pdfBytes);
        ParsearCmap(cmapText, map);
        return map;
    }

    private static void ParsearCmap(string cmapText, ToUnicodeMap map)
    {
        Match csMatch = CodeSpaceRegex().Match(cmapText);
        if (csMatch.Success)
        {
            string hexToken = csMatch.Groups[1].Value;
            map.CodeByteLength = Math.Max(1, hexToken.Length / 2);
        }

        foreach (Match block in BfCharBlockRegex().Matches(cmapText))
        {
            foreach (Match pair in BfCharPairRegex().Matches(block.Groups[1].Value))
            {
                int code = int.Parse(pair.Groups[1].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                string unicode = DecodificarHexUtf16Be(pair.Groups[2].Value);
                map.CharMap[code] = unicode;
            }
        }

        foreach (Match block in BfRangeBlockRegex().Matches(cmapText))
        {
            string body = block.Groups[1].Value;
            foreach (Match line in BfRangeArrayRegex().Matches(body))
            {
                int start = int.Parse(line.Groups[1].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                int end = int.Parse(line.Groups[2].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                MatchCollection targets = HexTokenRegex().Matches(line.Groups[3].Value);
                for (int i = 0; i < targets.Count && start + i <= end; i++)
                {
                    map.CharMap[start + i] = DecodificarHexUtf16Be(targets[i].Groups[1].Value);
                }
            }

            foreach (Match line in BfRangeScalarRegex().Matches(body))
            {
                int start = int.Parse(line.Groups[1].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                int end = int.Parse(line.Groups[2].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                string destHex = line.Groups[3].Value;
                if (int.TryParse(destHex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int destBase))
                {
                    for (int code = start; code <= end; code++)
                    {
                        int unicodeVal = destBase + (code - start);
                        map.CharMap[code] = char.ConvertFromUtf32(unicodeVal);
                    }
                }
            }
        }
    }

    private static string DecodificarHexUtf16Be(string hex)
    {
        if (hex.Length % 2 != 0)
        {
            hex += "0";
        }

        byte[] bytes = new byte[hex.Length / 2];
        for (int i = 0; i < bytes.Length; i++)
        {
            bytes[i] = byte.Parse(hex.AsSpan(i * 2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        }

        if (bytes.Length == 1)
        {
            return ((char)bytes[0]).ToString();
        }

        return Encoding.BigEndianUnicode.GetString(bytes);
    }

    private static string DescomprimirStreamComoLatin1(PdfObjectEntry obj, byte[] pdfBytes)
    {
        if (obj.StreamStart < 0 || obj.StreamLength <= 0)
        {
            return string.Empty;
        }

        bool isFlate = obj.DictionaryText.Contains("/FlateDecode", StringComparison.Ordinal);
        if (!isFlate)
        {
            return Encoding.Latin1.GetString(pdfBytes, obj.StreamStart, obj.StreamLength);
        }

        try
        {
            using MemoryStream ms = new(pdfBytes, obj.StreamStart, obj.StreamLength);
            using ZLibStream zs = new(ms, CompressionMode.Decompress);
            using MemoryStream outMs = new();
            zs.CopyTo(outMs);
            return Encoding.Latin1.GetString(outMs.ToArray());
        }
        catch
        {
            return string.Empty;
        }
    }

    private static Dictionary<string, int> ResolverMapaReferencias(string dictText, string sectionName)
    {
        Dictionary<string, int> result = [];
        int keyIdx = dictText.IndexOf($"/{sectionName}", StringComparison.Ordinal);
        if (keyIdx < 0)
        {
            return result;
        }

        int openIdx = dictText.IndexOf("<<", keyIdx, StringComparison.Ordinal);
        if (openIdx < 0)
        {
            return result;
        }

        int closeIdx = EncontrarCierreDiccionario(dictText, openIdx);
        if (closeIdx < 0)
        {
            return result;
        }

        string subDict = dictText[openIdx..closeIdx];
        foreach (Match m in NamedObjRefRegex().Matches(subDict))
        {
            string name = m.Groups[1].Value;
            int id = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
            result[name] = id;
        }

        return result;
    }

    private static int EncontrarCierreDiccionario(string text, int openIdx)
    {
        int depth = 0;
        for (int i = openIdx; i < text.Length - 1; i++)
        {
            if (text[i] == '<' && text[i + 1] == '<')
            {
                depth++;
                i++;
            }
            else if (text[i] == '>' && text[i + 1] == '>')
            {
                depth--;
                i++;
                if (depth == 0)
                {
                    return i + 1;
                }
            }
        }

        return -1;
    }

    private static List<int> ResolverListaReferencias(string dictText, string keyName)
    {
        List<int> ids = [];
        Match arrayMatch = Regex.Match(dictText, $@"/{keyName}\s*\[([^\]]*)\]");
        if (arrayMatch.Success)
        {
            foreach (Match m in ObjRefRegex().Matches(arrayMatch.Groups[1].Value))
            {
                ids.Add(int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture));
            }

            return ids;
        }

        Match singleMatch = Regex.Match(dictText, $@"/{keyName}\s+(\d+)\s+\d+\s+R");
        if (singleMatch.Success)
        {
            ids.Add(int.Parse(singleMatch.Groups[1].Value, CultureInfo.InvariantCulture));
        }

        return ids;
    }

    private static void ExtraerTextoDeContentStream(
        string stream,
        Dictionary<string, ToUnicodeMap> fonts,
        StringBuilder output)
    {
        ToUnicodeMap? currentFont = null;
        double currentY = double.NaN;
        double lineStartX = 0;
        double currentFontSize = 10;

        int i = 0;
        int n = stream.Length;
        List<object> operands = [];

        while (i < n)
        {
            SkipWhitespaceAndComments(stream, ref i);
            if (i >= n)
            {
                break;
            }

            char c = stream[i];

            if (c == '(')
            {
                operands.Add(LeerLiteralString(stream, ref i));
                continue;
            }

            if (c == '<')
            {
                if (i + 1 < n && stream[i + 1] == '<')
                {
                    int dictEnd = EncontrarCierreDiccionario(stream, i);
                    string dictSlice = dictEnd > i ? stream[i..dictEnd] : "<<>>";
                    // Detectar /ActualText<FEFF0009> (tabulador)
                    if (dictSlice.Contains("/ActualText", StringComparison.Ordinal) &&
                        dictSlice.Contains("FEFF0009", StringComparison.OrdinalIgnoreCase))
                    {
                        operands.Add(new ActualTextMarker(" "));
                    }

                    i = dictEnd > i ? dictEnd : i + 2;
                }
                else
                {
                    operands.Add(LeerHexString(stream, ref i));
                }

                continue;
            }

            if (c == '[')
            {
                operands.Add(LeerArray(stream, ref i));
                continue;
            }

            if (c == '/')
            {
                operands.Add(LeerNombre(stream, ref i));
                continue;
            }

            string token = LeerToken(stream, ref i);
            if (string.IsNullOrEmpty(token))
            {
                i++;
                continue;
            }

            if (double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out double numVal))
            {
                operands.Add(numVal);
                continue;
            }

            switch (token)
            {
                case "BT":
                    currentY = double.NaN;
                    operands.Clear();
                    break;

                case "ET":
                    if (output.Length > 0 && output[^1] != '\n')
                    {
                        output.Append('\n');
                    }

                    operands.Clear();
                    break;

                case "Tf":
                    if (operands.Count >= 2 && operands[^2] is string fontAlias && operands[^1] is double fSize)
                    {
                        string cleanAlias = fontAlias.TrimStart('/');
                        fonts.TryGetValue(cleanAlias, out currentFont);
                        currentFontSize = fSize > 0 ? fSize : currentFontSize;
                    }

                    operands.Clear();
                    break;

                case "Tm":
                    if (operands.Count >= 6 &&
                        operands[^2] is double tmX &&
                        operands[^1] is double tmY)
                    {
                        AjustarSaltoPorPosicion(tmX, tmY, ref lineStartX, ref currentY, currentFontSize, output);
                    }

                    operands.Clear();
                    break;

                case "Td":
                case "TD":
                    if (operands.Count >= 2 &&
                        operands[^2] is double tdX &&
                        operands[^1] is double tdY)
                    {
                        if (Math.Abs(tdY) > 1.0)
                        {
                            AppendNewLine(output);
                            currentY = double.IsNaN(currentY) ? 0 : currentY + tdY;
                        }
                        else if (tdX > 2.5 && output.Length > 0 && output[^1] is not (' ' or '\n'))
                        {
                            output.Append(' ');
                        }
                    }

                    operands.Clear();
                    break;

                case "T*":
                    AppendNewLine(output);
                    operands.Clear();
                    break;

                case "Tj":
                case "'":
                case "\"":
                    if (token != "Tj")
                    {
                        AppendNewLine(output);
                    }

                    if (operands.Count >= 1 && operands[^1] is byte[] rawBytes)
                    {
                        output.Append(DecodificarBytesConFuente(rawBytes, currentFont));
                    }

                    operands.Clear();
                    break;

                case "TJ":
                    if (operands.Count >= 1 && operands[^1] is List<object> arr)
                    {
                        foreach (object item in arr)
                        {
                            if (item is byte[] itemBytes)
                            {
                                output.Append(DecodificarBytesConFuente(itemBytes, currentFont));
                            }
                            else if (item is double kern && kern < -160)
                            {
                                if (output.Length > 0 && output[^1] is not (' ' or '\n'))
                                {
                                    output.Append(' ');
                                }
                            }
                        }
                    }

                    operands.Clear();
                    break;

                case "BDC":
                    if (operands.Any(o => o is ActualTextMarker))
                    {
                        if (output.Length > 0 && output[^1] is not (' ' or '\n'))
                        {
                            output.Append(' ');
                        }
                    }

                    operands.Clear();
                    break;

                default:
                    operands.Clear();
                    break;
            }
        }
    }

    private sealed record ActualTextMarker(string Text);

    private static void AjustarSaltoPorPosicion(
        double x,
        double y,
        ref double lineStartX,
        ref double currentY,
        double fontSize,
        StringBuilder output)
    {
        if (double.IsNaN(currentY))
        {
            currentY = y;
            lineStartX = x;
            return;
        }

        double deltaY = Math.Abs(y - currentY);
        if (deltaY > Math.Max(2.5, fontSize * 0.35))
        {
            AppendNewLine(output);
            currentY = y;
            lineStartX = x;
        }
        else if (x > lineStartX + fontSize * 0.25 && output.Length > 0 && output[^1] is not (' ' or '\n'))
        {
            output.Append(' ');
        }
    }

    private static void AppendNewLine(StringBuilder sb)
    {
        if (sb.Length > 0 && sb[^1] != '\n')
        {
            sb.Append('\n');
        }
    }

    private static string DecodificarBytesConFuente(byte[] rawBytes, ToUnicodeMap? font)
    {
        if (rawBytes.Length == 0)
        {
            return string.Empty;
        }

        if (font is null || !font.HasEntries)
        {
            return WinAnsi.GetString(rawBytes);
        }

        StringBuilder sb = new(rawBytes.Length);
        int step = font.CodeByteLength == 2 ? 2 : 1;

        for (int i = 0; i < rawBytes.Length; i += step)
        {
            int code = step == 2 && i + 1 < rawBytes.Length
                ? (rawBytes[i] << 8) | rawBytes[i + 1]
                : rawBytes[i];

            if (font.CharMap.TryGetValue(code, out string? mapped))
            {
                sb.Append(mapped);
            }
            else if (step == 1)
            {
                sb.Append(WinAnsi.GetString(rawBytes, i, 1));
            }
        }

        return sb.ToString();
    }

    private static void SkipWhitespaceAndComments(string s, ref int i)
    {
        while (i < s.Length)
        {
            char ch = s[i];
            if (char.IsWhiteSpace(ch))
            {
                i++;
                continue;
            }

            if (ch == '%')
            {
                while (i < s.Length && s[i] is not ('\r' or '\n'))
                {
                    i++;
                }

                continue;
            }

            break;
        }
    }

    private static byte[] LeerLiteralString(string s, ref int i)
    {
        i++; // saltar '('
        List<byte> bytes = [];
        int depth = 1;

        while (i < s.Length && depth > 0)
        {
            char c = s[i++];
            if (c == '(')
            {
                depth++;
                bytes.Add((byte)'(');
            }
            else if (c == ')')
            {
                depth--;
                if (depth > 0)
                {
                    bytes.Add((byte)')');
                }
            }
            else if (c == '\\' && i < s.Length)
            {
                char esc = s[i++];
                switch (esc)
                {
                    case 'n': bytes.Add((byte)'\n'); break;
                    case 'r': bytes.Add((byte)'\r'); break;
                    case 't': bytes.Add((byte)'\t'); break;
                    case 'b': bytes.Add((byte)'\b'); break;
                    case 'f': bytes.Add((byte)'\f'); break;
                    case '(': bytes.Add((byte)'('); break;
                    case ')': bytes.Add((byte)')'); break;
                    case '\\': bytes.Add((byte)'\\'); break;
                    case '\r':
                        if (i < s.Length && s[i] == '\n') i++;
                        break;
                    case '\n':
                        break;
                    default:
                        if (esc is >= '0' and <= '7')
                        {
                            int oct = esc - '0';
                            for (int k = 0; k < 2 && i < s.Length && s[i] is >= '0' and <= '7'; k++)
                            {
                                oct = (oct * 8) + (s[i++] - '0');
                            }

                            bytes.Add((byte)(oct & 0xFF));
                        }
                        else
                        {
                            bytes.Add((byte)esc);
                        }

                        break;
                }
            }
            else
            {
                bytes.Add((byte)c);
            }
        }

        return [.. bytes];
    }

    private static byte[] LeerHexString(string s, ref int i)
    {
        i++; // saltar '<'
        StringBuilder hex = new();
        while (i < s.Length && s[i] != '>')
        {
            char ch = s[i++];
            if (!char.IsWhiteSpace(ch))
            {
                hex.Append(ch);
            }
        }

        if (i < s.Length && s[i] == '>')
        {
            i++;
        }

        if (hex.Length % 2 != 0)
        {
            hex.Append('0');
        }

        byte[] result = new byte[hex.Length / 2];
        for (int k = 0; k < result.Length; k++)
        {
            byte.TryParse(hex.ToString(k * 2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out result[k]);
        }

        return result;
    }

    private static List<object> LeerArray(string s, ref int i)
    {
        i++; // saltar '['
        List<object> items = [];
        while (i < s.Length)
        {
            SkipWhitespaceAndComments(s, ref i);
            if (i >= s.Length)
            {
                break;
            }

            if (s[i] == ']')
            {
                i++;
                break;
            }

            if (s[i] == '(')
            {
                items.Add(LeerLiteralString(s, ref i));
            }
            else if (s[i] == '<')
            {
                items.Add(LeerHexString(s, ref i));
            }
            else
            {
                string tok = LeerToken(s, ref i);
                if (double.TryParse(tok, NumberStyles.Float, CultureInfo.InvariantCulture, out double d))
                {
                    items.Add(d);
                }
            }
        }

        return items;
    }

    private static string LeerNombre(string s, ref int i)
    {
        int start = i;
        i++;
        while (i < s.Length && !char.IsWhiteSpace(s[i]) && s[i] is not ('/' or '[' or ']' or '(' or ')' or '<' or '>'))
        {
            i++;
        }

        return s[start..i];
    }

    private static string LeerToken(string s, ref int i)
    {
        int start = i;
        while (i < s.Length && !char.IsWhiteSpace(s[i]) && s[i] is not ('/' or '[' or ']' or '(' or ')' or '<' or '>'))
        {
            i++;
        }

        return s[start..i];
    }

    [GeneratedRegex(@"(?:^|\r|\n)(\d+)\s+\d+\s+obj\b")]
    private static partial Regex ObjHeaderRegex();

    [GeneratedRegex(@"(?<!end)stream(?:\r\n|\r|\n)")]
    private static partial Regex StreamStartRegex();

    [GeneratedRegex(@"/Pages\s+(\d+)\s+\d+\s+R")]
    private static partial Regex PagesRefRegex();

    [GeneratedRegex(@"/Kids\s*\[([^\]]+)\]")]
    private static partial Regex KidsArrayRegex();

    [GeneratedRegex(@"(\d+)\s+\d+\s+R")]
    private static partial Regex ObjRefRegex();

    [GeneratedRegex(@"/([A-Za-z0-9_.\-]+)\s+(\d+)\s+\d+\s+R")]
    private static partial Regex NamedObjRefRegex();

    [GeneratedRegex(@"/ToUnicode\s+(\d+)\s+\d+\s+R")]
    private static partial Regex ToUnicodeRefRegex();

    [GeneratedRegex(@"begincodespacerange\s*<([0-9A-Fa-f]+)>")]
    private static partial Regex CodeSpaceRegex();

    [GeneratedRegex(@"beginbfchar([\s\S]*?)endbfchar")]
    private static partial Regex BfCharBlockRegex();

    [GeneratedRegex(@"<([0-9A-Fa-f]+)>\s*<([0-9A-Fa-f]+)>")]
    private static partial Regex BfCharPairRegex();

    [GeneratedRegex(@"beginbfrange([\s\S]*?)endbfrange")]
    private static partial Regex BfRangeBlockRegex();

    [GeneratedRegex(@"<([0-9A-Fa-f]+)>\s*<([0-9A-Fa-f]+)>\s*\[([^\]]+)\]")]
    private static partial Regex BfRangeArrayRegex();

    [GeneratedRegex(@"<([0-9A-Fa-f]+)>\s*<([0-9A-Fa-f]+)>\s*<([0-9A-Fa-f]+)>")]
    private static partial Regex BfRangeScalarRegex();

    [GeneratedRegex(@"<([0-9A-Fa-f]+)>")]
    private static partial Regex HexTokenRegex();
}
