using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using ChatbotEstatutoUasd.Web.Models;

namespace ChatbotEstatutoUasd.Web.Services.Pdf;

/// <summary>
/// Segmenta las páginas extraídas del PDF del Estatuto Orgánico de la UASD en artículos
/// estructurados con su Título/Capítulo oficial, rango de páginas y entradas del Glosario oficial.
/// </summary>
public sealed partial class EstatutoParser
{
    private static readonly (int MinArt, int MaxArt, string Titulo, string Capitulo)[] MapaCapitulos =
    [
        (1, 11, "Naturaleza, Misión, Principios y Fines", "Capítulo I: De la Universidad, Misión, Principios y Fines"),
        (12, 22, "Organización Académica y Territorial", "Capítulo II: Estructura, Facultades, Escuelas, Recintos, Centros y Subcentros"),
        (23, 24, "Planificación y Organismos de Gobierno", "Capítulo III: Planificación y Organismos de Gobierno"),
        (25, 31, "Órganos Supremos de Gobierno", "Capítulo IV: Del Claustro Mayor y Claustro Menor"),
        (32, 34, "Dirección Superior", "Capítulo V: Del Consejo Universitario"),
        (35, 38, "Autoridades Ejecutivas", "Capítulo VI: De la Rectoría y del Rector/a"),
        (39, 43, "Autoridades Ejecutivas", "Capítulo VII: De los Vicerrectores y Vicerrectorías"),
        (44, 48, "Autoridades Ejecutivas", "Capítulo VIII: De la Secretaría General"),
        (49, 52, "Gobierno de las Facultades", "Capítulo IX: De la Asamblea de Facultad"),
        (53, 56, "Gobierno de las Facultades", "Capítulo X: Del Consejo Directivo de Facultad"),
        (57, 63, "Dirección de Facultades y Escuelas", "Capítulo XI: De los Decanos, Vicedecanos y Directores de Escuela"),
        (64, 96, "Comunidad Universitaria", "Capítulo XII: Del Personal Docente y de Investigación"),
        (97, 103, "Comunidad Universitaria", "Capítulo XIII: De los Estudiantes, Derechos, Deberes y Bienestar"),
        (104, 108, "Comunidad Universitaria", "Capítulo XIV: De la Representación Estudiantil"),
        (109, 110, "Comunidad Universitaria", "Capítulo XV: Del Personal Administrativo"),
        (111, 115, "Patrimonio y Recursos", "Capítulo XVI: Del Patrimonio Universitario"),
        (116, 117, "Autonomía y Fuero Universitario", "Capítulo XVII: De la Inviolabilidad de los Recintos"),
        (118, 127, "Identidad Institucional", "Capítulo XVIII: De la Imagen y Símbolos Universitarios"),
        (128, 133, "Régimen Electoral", "Capítulo XIX: De las Elecciones Universitarias"),
        (134, 136, "Ética y Transparencia", "Capítulo XX: De la Transparencia Universitaria"),
        (137, 145, "Disposiciones Especiales", "Capítulo XXI: Políticas Institucionales y Disposiciones Varias"),
        (146, 200, "Reforma Estatutaria", "Capítulo XXII: Disposiciones Finales y Reforma del Estatuto")
    ];

    /// <summary>
    /// Convierte las páginas extraídas en un <see cref="DocumentoEstatuto"/> estructurado.
    /// </summary>
    public DocumentoEstatuto Parsear(IReadOnlyList<PaginaExtraida> paginas)
    {
        List<EstatutoArticulo> articulos = [];
        EstatutoArticulo? articuloEnCurso = null;
        StringBuilder bufferArticulo = new();
        bool cuerpoIniciado = false;
        bool enGlosario = false;

        foreach (PaginaExtraida pagina in paginas)
        {
            if (EsPaginaDeIndice(pagina.Texto))
            {
                continue;
            }

            if (pagina.NumeroPagina >= 95 &&
                pagina.Texto.Contains("GLOSARIO", StringComparison.OrdinalIgnoreCase))
            {
                CerrarArticuloActual(articuloEnCurso, bufferArticulo, articulos);
                articuloEnCurso = null;
                enGlosario = true;
                continue;
            }

            List<string> lineas = LimpiarLineasPagina(pagina.Texto);
            if (lineas.Count == 0)
            {
                continue;
            }

            if (enGlosario)
            {
                ParsearPaginaGlosario(lineas, pagina.NumeroPagina, ref articuloEnCurso, bufferArticulo, articulos);
                continue;
            }

            for (int i = 0; i < lineas.Count; i++)
            {
                string linea = lineas[i];

                if (EsEncabezadoDecorativoCorrupto(linea))
                {
                    continue;
                }

                // Detectar inicio de Artículo (Art. X / Artículo X / ARTÍCULO X)
                Match artMatch = ArticuloInicioRegex().Match(linea);
                if (artMatch.Success)
                {
                    cuerpoIniciado = true;
                    CerrarArticuloActual(articuloEnCurso, bufferArticulo, articulos);

                    int numArt = int.Parse(artMatch.Groups[1].Value, CultureInfo.InvariantCulture);
                    string restoLinea = artMatch.Groups[2].Value.TrimStart(' ', '.', '-', '–', '—', ':');
                    (string titulo, string capitulo) = ResolverUbicacionCapitulo(numArt);

                    articuloEnCurso = new EstatutoArticulo
                    {
                        Id = $"art-{numArt}",
                        NumeroArticulo = numArt,
                        Etiqueta = $"Artículo {numArt}",
                        Titulo = titulo,
                        Capitulo = capitulo,
                        Seccion = string.Empty,
                        PaginaInicio = pagina.NumeroPagina,
                        PaginaFin = pagina.NumeroPagina
                    };

                    bufferArticulo.Clear();
                    if (!string.IsNullOrWhiteSpace(restoLinea))
                    {
                        bufferArticulo.Append(restoLinea);
                    }

                    continue;
                }

                if (!cuerpoIniciado || articuloEnCurso is null)
                {
                    continue;
                }

                // Detener en la página de cierre/firmas (página 94)
                if (pagina.NumeroPagina == 94 &&
                    linea.StartsWith("Aprobado por el Claustro Mayor", StringComparison.OrdinalIgnoreCase))
                {
                    break;
                }

                articuloEnCurso.PaginaFin = pagina.NumeroPagina;
                AgregarLineaABuffer(bufferArticulo, linea);
            }
        }

        CerrarArticuloActual(articuloEnCurso, bufferArticulo, articulos);

        List<TituloResumen> titulos = articulos
            .GroupBy(a => a.Titulo)
            .Select(g => new TituloResumen
            {
                Nombre = g.Key,
                CantidadArticulos = g.Count(),
                PaginaInicio = g.Min(x => x.PaginaInicio),
                Capitulos = g.Select(x => x.Capitulo)
                    .Where(c => !string.IsNullOrWhiteSpace(c))
                    .Distinct()
                    .ToList()
            })
            .ToList();

        return new DocumentoEstatuto
        {
            FechaExtraccionUtc = DateTime.UtcNow,
            TotalPaginas = paginas.Count,
            TotalArticulos = articulos.Count,
            Titulos = titulos,
            Articulos = articulos
        };
    }

    private static void ParsearPaginaGlosario(
        List<string> lineas,
        int numeroPagina,
        ref EstatutoArticulo? actual,
        StringBuilder buffer,
        List<EstatutoArticulo> articulos)
    {
        if (numeroPagina >= 113)
        {
            return;
        }

        foreach (string linea in lineas)
        {
            if (linea.StartsWith("Este Estatuto Orgánico", StringComparison.OrdinalIgnoreCase))
            {
                break;
            }

            Match glosMatch = GlosarioItemRegex().Match(linea);
            if (glosMatch.Success)
            {
                CerrarArticuloActual(actual, buffer, articulos);

                int num = int.Parse(glosMatch.Groups[1].Value, CultureInfo.InvariantCulture);
                string termino = glosMatch.Groups[2].Value.Trim();
                string resto = glosMatch.Groups[3].Value.Trim();

                actual = new EstatutoArticulo
                {
                    Id = $"glosario-{num}",
                    NumeroArticulo = null,
                    Etiqueta = $"Glosario #{num}: {termino}",
                    Titulo = "Glosario Oficial de Términos",
                    Capitulo = "Glosario (Resolución No. 2012-083)",
                    Seccion = termino,
                    PaginaInicio = numeroPagina,
                    PaginaFin = numeroPagina
                };

                buffer.Clear();
                buffer.Append(termino).Append(": ");
                if (!string.IsNullOrWhiteSpace(resto))
                {
                    buffer.Append(resto);
                }

                continue;
            }

            if (actual is not null)
            {
                actual.PaginaFin = numeroPagina;
                AgregarLineaABuffer(buffer, linea);
            }
        }
    }

    private static (string Titulo, string Capitulo) ResolverUbicacionCapitulo(int numeroArticulo)
    {
        foreach (var (min, max, titulo, capitulo) in MapaCapitulos)
        {
            if (numeroArticulo >= min && numeroArticulo <= max)
            {
                return (titulo, capitulo);
            }
        }

        return ("Estatuto Orgánico", "Disposiciones Generales");
    }

    private static bool EsPaginaDeIndice(string texto)
    {
        if (string.IsNullOrWhiteSpace(texto))
        {
            return true;
        }

        int lineasConPuntos = DotLeaderRegex().Matches(texto).Count;
        if (lineasConPuntos >= 4)
        {
            return true;
        }

        string upper = texto.ToUpperInvariant();
        return (upper.Contains("ÍNDICE", StringComparison.Ordinal) ||
                upper.Contains("CONTENIDO", StringComparison.Ordinal)) &&
               lineasConPuntos >= 2;
    }

    private static List<string> LimpiarLineasPagina(string texto)
    {
        string[] rawLines = texto.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        List<string> limpias = new(rawLines.Length);

        foreach (string raw in rawLines)
        {
            string line = MultiSpaceRegex().Replace(raw.Trim(), " ");
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            // Remover marcas de cabecera/pie de página repetitivas del PDF
            line = RuidoCabeceraInlineRegex().Replace(line, " ").Trim();
            if (string.IsNullOrWhiteSpace(line) || SoloNumeroRegex().IsMatch(line))
            {
                continue;
            }

            if (line.Equals("ESTATUTO ORGÁNICO", StringComparison.OrdinalIgnoreCase) ||
                line.Equals("ESTATUTO ORGANICO", StringComparison.OrdinalIgnoreCase) ||
                line.Equals("UNIVERSIDAD AUTÓNOMA DE SANTO DOMINGO", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            limpias.Add(line);
        }

        return limpias;
    }

    private static bool EsEncabezadoDecorativoCorrupto(string linea)
    {
        if (linea is "ÓIÓVOS" or "C Deri" or "CXI Dsiosoas")
        {
            return true;
        }

        if ((linea.StartsWith("C1 ", StringComparison.Ordinal) ||
             linea.StartsWith("CX ", StringComparison.Ordinal) ||
             linea.StartsWith("C ", StringComparison.Ordinal)) &&
            linea.Length <= 35 &&
            !linea.Contains("Art", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return false;
    }

    private static void AgregarLineaABuffer(StringBuilder buffer, string linea)
    {
        if (buffer.Length == 0)
        {
            buffer.Append(linea);
            return;
        }

        // Caso 1: La línea anterior terminó con un guion de corte silábico ("Universi-" o "Universi -")
        if (buffer[^1] == '-')
        {
            // Verificar si hay un espacio antes del guion (ej. "Universi -")
            if (buffer.Length >= 2 && buffer[^2] == ' ')
            {
                // Si la línea siguiente inicia con minúscula, es palabra partida
                if (linea.Length > 0 && char.IsLower(linea[0]))
                {
                    buffer.Length -= 2;
                    buffer.Append(linea);
                    return;
                }
            }
            else if (linea.Length > 0 && char.IsLower(linea[0]))
            {
                buffer.Length -= 1;
                buffer.Append(linea);
                return;
            }
        }

        // Caso 2: La línea actual es únicamente "-" (guion suelto entre dos líneas de palabra partida)
        if (linea == "-")
        {
            buffer.Append('\u0001'); // marcador temporal de unión silábica
            return;
        }

        // Caso 3: Si el buffer termina en marcador de unión silábica, unir sin espacio
        if (buffer[^1] == '\u0001')
        {
            buffer.Length -= 1;
            buffer.Append(linea);
            return;
        }

        if (EsInicioDeIncisoOLista(linea))
        {
            buffer.Append('\n').Append(linea);
            return;
        }

        buffer.Append(' ').Append(linea);
    }

    private static bool EsInicioDeIncisoOLista(string linea) =>
        IncisoRegex().IsMatch(linea);

    private static void CerrarArticuloActual(
        EstatutoArticulo? actual,
        StringBuilder buffer,
        List<EstatutoArticulo> lista)
    {
        if (actual is null)
        {
            return;
        }

        string textoFinal = buffer.ToString().Replace("\u0001", string.Empty, StringComparison.Ordinal);
        textoFinal = MultiSpaceRegex().Replace(textoFinal.Trim(), " ");
        textoFinal = textoFinal.Replace(" \n", "\n", StringComparison.Ordinal)
            .Replace("\n ", "\n", StringComparison.Ordinal);

        if (string.IsNullOrWhiteSpace(textoFinal))
        {
            return;
        }

        actual.Texto = textoFinal;

        if (lista.Any(a => a.Id.Equals(actual.Id, StringComparison.OrdinalIgnoreCase)))
        {
            int sufijo = 2;
            while (lista.Any(a => a.Id.Equals($"{actual.Id}-{sufijo}", StringComparison.OrdinalIgnoreCase)))
            {
                sufijo++;
            }

            actual.Id = $"{actual.Id}-{sufijo}";
        }

        lista.Add(actual);
    }

    [GeneratedRegex(@"^(?:Art[íi]culo|Art\.?)\s*(\d+)\s*(?:[°º\.:\-–—]*)\s*(.*)$", RegexOptions.IgnoreCase)]
    private static partial Regex ArticuloInicioRegex();

    [GeneratedRegex(@"^(\d{1,2})\.\s+([A-ZÁÉÍÓÚÑ][A-Za-zÁÉÍÓÚáéíóúÑñ0-9 /\-]{2,60}):\s*(.*)$")]
    private static partial Regex GlosarioItemRegex();

    [GeneratedRegex(@"\b(?:robeaMayor|atOr|lirobo|eejUrsio)\b(?:\s+\d{1,2})?")]
    private static partial Regex RuidoCabeceraInlineRegex();

    [GeneratedRegex(@"\.{4,}\s*\d+")]
    private static partial Regex DotLeaderRegex();

    [GeneratedRegex(@"^\d{1,3}$")]
    private static partial Regex SoloNumeroRegex();

    [GeneratedRegex(@"^(?:[a-z]\)|[0-9]{1,2}\)|[ivx]+\)|P[áa]rrafo\b|Transitorio\b|[•\-–])", RegexOptions.IgnoreCase)]
    private static partial Regex IncisoRegex();

    [GeneratedRegex(@"[ \t]{2,}")]
    private static partial Regex MultiSpaceRegex();
}
