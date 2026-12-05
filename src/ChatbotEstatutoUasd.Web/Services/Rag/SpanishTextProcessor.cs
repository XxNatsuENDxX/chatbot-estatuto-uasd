using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace ChatbotEstatutoUasd.Web.Services.Rag;

/// <summary>
/// Procesador de lenguaje natural en español orientado al dominio universitario del Estatuto Orgánico de la UASD.
/// Realiza normalización Unicode, eliminación de stopwords, stemming ligero, expansión semántica
/// y detección de saludos o referencias explícitas a artículos.
/// </summary>
public sealed partial class SpanishTextProcessor
{
    private static readonly HashSet<string> StopWords = new(StringComparer.Ordinal)
    {
        "a", "acerca", "al", "algo", "algun", "alguna", "algunas", "alguno", "algunos",
        "ante", "aqui", "asi", "aun", "bajo", "bien", "cada", "como", "con", "contra",
        "cual", "cuales", "cuando", "cuanto", "de", "del", "desde", "donde", "dos",
        "el", "ella", "ellas", "ello", "ellos", "en", "entre", "era", "es", "esa",
        "esas", "ese", "eso", "esos", "esta", "establece", "estan", "estas", "este",
        "esto", "estos", "fue", "fueron", "ha", "han", "hasta", "hay", "la", "las",
        "le", "les", "lo", "los", "mas", "me", "mi", "mis", "mismo", "mucho", "muy",
        "nada", "ni", "no", "nos", "nosotros", "o", "os", "otra", "otras", "otro",
        "otros", "para", "pero", "por", "porque", "que", "quien", "quienes", "se",
        "segun", "ser", "si", "sin", "sobre", "son", "su", "sus", "tal", "tambien",
        "te", "tener", "tiene", "tienen", "todo", "todos", "tu", "tus", "un", "una",
        "unas", "uno", "unos", "usted", "ustedes", "y", "ya", "yo",
        "estatuto", "organico", "universidad", "uasd", "universitario", "universitaria"
    };

    private static readonly HashSet<string> SaludosTokens = new(StringComparer.Ordinal)
    {
        "hola", "buenas", "buenos", "dias", "tardes", "noches", "saludos",
        "hey", "ola", "ayuda", "gracias", "quien", "eres", "funciona"
    };

    /// <summary>
    /// Mapa de expansión semántica bidireccional/contextual para consultas jurídicas universitarias.
    /// </summary>
    private static readonly Dictionary<string, string[]> SinonimosDominio = new(StringComparer.Ordinal)
    {
        ["docente"] = ["profesor", "profesores", "maestro", "catedratico", "academico", "ensenanza"],
        ["profesor"] = ["docente", "academico", "catedra", "carrera"],
        ["estudiante"] = ["estudiantado", "alumno", "alumna", "bachiller", "inscrito"],
        ["alumno"] = ["estudiante", "estudiantado", "inscrito"],
        ["disciplinario"] = ["disciplina", "sancion", "sanciones", "falta", "faltas", "infraccion", "medida", "amonestacion", "suspension", "expulsion", "etica", "tribunal"],
        ["disciplina"] = ["disciplinario", "sancion", "falta", "orden", "conducta"],
        ["sancion"] = ["disciplinario", "disciplina", "falta", "penalidad", "suspension"],
        ["postgrado"] = ["posgrado", "maestria", "doctorado", "especialidad", "cuarto", "nivel"],
        ["posgrado"] = ["postgrado", "maestria", "doctorado", "especialidad"],
        ["recinto"] = ["recintos", "centro", "centros", "subcentro", "subcentros", "regional", "sede"],
        ["centro"] = ["centros", "recinto", "subcentro", "regional"],
        ["bienestar"] = ["asistencia", "beca", "becas", "salud", "comedor", "deporte", "cultura", "orientacion"],
        ["patrimonio"] = ["bienes", "propiedad", "recursos", "presupuesto", "financiero", "rentas", "fondo"],
        ["autonomia"] = ["autonomo", "inviolabilidad", "fuero", "constitucion", "descentralizada", "independencia"],
        ["gobierno"] = ["organismo", "organismos", "autoridad", "autoridades", "cogobierno", "direccion"],
        ["mision"] = ["proposito", "objetivo", "vision", "fines"],
        ["fines"] = ["finalidad", "objetivos", "metas", "mision", "proposito"],
        ["principios"] = ["valores", "criterios", "fundamentos", "orientan"],
        ["rector"] = ["rectoria", "rectora", "ejecutivo", "maxima"],
        ["vicerrector"] = ["vicerrectores", "vicerrectoria", "vicerrectorias"],
        ["decano"] = ["decana", "decanato", "vicedecano", "facultad"],
        ["escuela"] = ["escuelas", "director", "directora", "catedra", "departamento"],
        ["investigacion"] = ["investigador", "cientifica", "ciencia", "innovacion", "instituto"],
        ["extension"] = ["extensionista", "vinculacion", "sociedad", "comunidad", "cultural"],
        ["representacion"] = ["cogobierno", "delegado", "federacion", "voz", "voto"],
        ["derechos"] = ["prerrogativas", "garantias", "beneficios", "facultades"],
        ["deberes"] = ["obligaciones", "responsabilidades", "cumplir"],
        ["elecciones"] = ["electoral", "voto", "sufragio", "comicios", "claustro"]
    };

    /// <summary>
    /// Convierte el texto a minúsculas sin diacríticos preservando letras y números ASCII.
    /// </summary>
    public string Normalizar(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto))
        {
            return string.Empty;
        }

        string decomposed = texto.ToLowerInvariant().Normalize(NormalizationForm.FormD);
        StringBuilder sb = new(decomposed.Length);

        foreach (char ch in decomposed)
        {
            UnicodeCategory cat = CharUnicodeInfo.GetUnicodeCategory(ch);
            if (cat != UnicodeCategory.NonSpacingMark)
            {
                sb.Append(char.IsLetterOrDigit(ch) ? ch : ' ');
            }
        }

        return MultiSpaceRegex().Replace(sb.ToString(), " ").Trim();
    }

    /// <summary>
    /// Extrae tokens significativos (sin stopwords) con stemming ligero para indexación.
    /// </summary>
    public List<string> Tokenizar(string? texto, bool incluirPalabrasUasd = false)
    {
        string norm = Normalizar(texto);
        if (string.IsNullOrEmpty(norm))
        {
            return [];
        }

        string[] parts = norm.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        List<string> tokens = new(parts.Length);

        foreach (string raw in parts)
        {
            if (raw.Length < 2 && !char.IsDigit(raw[0]))
            {
                continue;
            }

            if (StopWords.Contains(raw))
            {
                if (!incluirPalabrasUasd || raw is not ("estatuto" or "universidad" or "uasd"))
                {
                    continue;
                }
            }

            tokens.Add(StemLigero(raw));
        }

        return tokens;
    }

    /// <summary>
    /// Extrae términos clave normalizados (sin stemming agresivo) junto con expansiones semánticas.
    /// </summary>
    public (List<string> TerminosBase, List<string> TerminosExpandidos) ExpandirConsulta(string consulta)
    {
        string norm = Normalizar(consulta);
        string[] parts = norm.Split(' ', StringSplitOptions.RemoveEmptyEntries);

        List<string> baseTokens = [];
        HashSet<string> expandidos = new(StringComparer.Ordinal);

        foreach (string word in parts)
        {
            if (word.Length < 2 || StopWords.Contains(word))
            {
                continue;
            }

            string stem = StemLigero(word);
            baseTokens.Add(stem);
            expandidos.Add(stem);

            if (SinonimosDominio.TryGetValue(word, out string[]? syns))
            {
                foreach (string s in syns)
                {
                    expandidos.Add(StemLigero(s));
                }
            }
        }

        return (baseTokens, expandidos.ToList());
    }

    /// <summary>
    /// Detecta si el usuario pregunta explícitamente por un número de artículo (ej. "artículo 32", "art. 7").
    /// </summary>
    public List<int> ExtraerNumerosDeArticulo(string consulta)
    {
        List<int> nums = [];
        foreach (Match m in ReferenciaArticuloRegex().Matches(consulta))
        {
            if (int.TryParse(m.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int num))
            {
                if (!nums.Contains(num))
                {
                    nums.Add(num);
                }
            }
        }

        return nums;
    }

    /// <summary>
    /// Indica si la entrada corresponde a un saludo o petición general de ayuda sin consulta sustantiva.
    /// </summary>
    public bool EsSaludoOAyuda(string consulta)
    {
        string norm = Normalizar(consulta);
        if (string.IsNullOrWhiteSpace(norm))
        {
            return false;
        }

        string[] words = norm.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0 || words.Length > 7)
        {
            return false;
        }

        // Si contiene términos sustantivos del Estatuto, no tratar como mero saludo
        if (words.Any(w => w is "articulo" or "rector" or "claustro" or "consejo" or "docente" or
                           "estudiante" or "autonomia" or "mision" or "facultad" or "patrimonio" or
                           "postgrado" or "posgrado" or "disciplinario" or "extension" or "investigacion"))
        {
            return false;
        }

        return words.All(w => SaludosTokens.Contains(w) || StopWords.Contains(w) || w is "como" or "estas" or "eres" or "puedes" or "hacer" or "uasd");
    }

    /// <summary>
    /// Stemmer ligero en español orientado a unificar plurales y sufijos nominales comunes.
    /// </summary>
    public static string StemLigero(string token)
    {
        if (token.Length <= 4)
        {
            return token;
        }

        // Normalizar variante común postgrado / posgrado
        if (token.StartsWith("postgrad", StringComparison.Ordinal))
        {
            return "posgrad";
        }

        string[] sufijos =
        [
            "aciones", "iciones", "amientos", "imientos", "idades",
            "acion", "icion", "amiento", "imiento", "idades",
            "adores", "adoras", "antes", "entes", "istas",
            "idades", "idad", "mente", "arios", "arias",
            "ario", "aria", "ales", "ivos", "ivas", "ivo", "iva",
            "ores", "oras", "es", "s"
        ];

        foreach (string suf in sufijos)
        {
            if (token.Length - suf.Length >= 4 && token.EndsWith(suf, StringComparison.Ordinal))
            {
                return token[..^suf.Length];
            }
        }

        return token;
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex MultiSpaceRegex();

    [GeneratedRegex(@"\b(?:art[íi]culos?|arts?\.?)\s*(?:n[úu]mero|nro\.?|no\.?)?\s*(\d{1,3})\b", RegexOptions.IgnoreCase)]
    private static partial Regex ReferenciaArticuloRegex();
}
