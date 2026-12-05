using ChatbotEstatutoUasd.Web.Models;

namespace ChatbotEstatutoUasd.Web.Services.Rag;

/// <summary>
/// Catálogo oficial de las 35 preguntas preelaboradas sobre el Estatuto Orgánico de la UASD,
/// organizadas por categorías temáticas para la interfaz web y sugerencias contextuales.
/// </summary>
public sealed class SuggestedQuestionsCatalog
{
    private static readonly IReadOnlyList<PreguntaSugeridaCategoriaDto> Categorias =
    [
        new(
            "identidad",
            "Identidad, Misión y Principios",
            [
                "¿Qué es la Universidad Autónoma de Santo Domingo?",
                "¿Cuál es la misión de la UASD?",
                "¿Cuáles son los fines de la Universidad?",
                "¿Cuáles son las funciones fundamentales de la UASD?",
                "¿Qué establece el Estatuto sobre la autonomía universitaria?",
                "¿Cuáles son los principios que orientan a la Universidad?"
            ]),
        new(
            "gobierno",
            "Gobierno y Autoridades",
            [
                "¿Cómo está organizada la Universidad?",
                "¿Cuáles son los organismos de gobierno de la UASD?",
                "¿Qué es el Claustro Mayor?",
                "¿Qué es el Claustro Menor?",
                "¿Qué es el Consejo Universitario?",
                "¿Quiénes integran el Consejo Universitario?",
                "¿Cuáles son las atribuciones del Consejo Universitario?",
                "¿Cuáles son las funciones del Rector?",
                "¿Cuáles son las funciones de los Vicerrectores?"
            ]),
        new(
            "academica",
            "Facultades, Escuelas y Recintos",
            [
                "¿Qué son las Facultades?",
                "¿Cómo se organizan las Facultades?",
                "¿Qué son los Consejos Directivos de Facultad?",
                "¿Cuáles son las funciones de los Decanos?",
                "¿Qué son las Escuelas?",
                "¿Cuáles son las funciones de los Directores de Escuela?",
                "¿Qué establece el Estatuto sobre los Recintos, Centros y Subcentros Universitarios?"
            ]),
        new(
            "comunidad",
            "Personal Docente y Estudiantes",
            [
                "¿Qué establece el Estatuto sobre el personal docente?",
                "¿Cuáles son los derechos del personal docente?",
                "¿Cuáles son los deberes del personal docente?",
                "¿Qué establece el Estatuto sobre los estudiantes?",
                "¿Cuáles son los derechos de los estudiantes?",
                "¿Cuáles son los deberes de los estudiantes?",
                "¿Qué establece el Estatuto sobre la representación estudiantil?"
            ]),
        new(
            "funciones",
            "Investigación, Postgrado, Extensión y Régimen",
            [
                "¿Qué establece el Estatuto sobre la investigación?",
                "¿Qué establece el Estatuto sobre el postgrado?",
                "¿Qué establece el Estatuto sobre la extensión universitaria?",
                "¿Qué establece el Estatuto sobre el bienestar universitario?",
                "¿Qué establece el Estatuto sobre el régimen disciplinario?",
                "¿Qué establece el Estatuto sobre el patrimonio universitario?"
            ])
    ];

    private static readonly IReadOnlyList<string> Destacadas =
    [
        "¿Qué es la Universidad Autónoma de Santo Domingo?",
        "¿Cuál es la misión de la UASD?",
        "¿Qué establece el Estatuto sobre la autonomía universitaria?",
        "¿Cuáles son los organismos de gobierno de la UASD?",
        "¿Cuáles son los derechos de los estudiantes?",
        "¿Qué establece el Estatuto sobre el régimen disciplinario?"
    ];

    public PreguntasSugeridasResponse ObtenerCatalogo() =>
        new(Categorias.SelectMany(c => c.Preguntas).Count(), Destacadas, Categorias);

    public IReadOnlyList<string> ObtenerTodas() =>
        Categorias.SelectMany(c => c.Preguntas).ToList();

    /// <summary>
    /// Selecciona hasta 3 preguntas relacionadas al tema consultado para continuar la conversación.
    /// </summary>
    public IReadOnlyList<string> SugerirRelacionadas(string consultaActual, int cantidad = 3)
    {
        string norm = QuitarTildes(consultaActual);
        IEnumerable<string> pool = Categorias
            .Where(c => c.Preguntas.Any(p => CompartenTema(p, norm)))
            .SelectMany(c => c.Preguntas)
            .Concat(Destacadas);

        return pool
            .Where(p => !p.Equals(consultaActual.Trim(), StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(cantidad)
            .ToList();
    }

    private static bool CompartenTema(string pregunta, string consultaSinTildes)
    {
        string pNorm = QuitarTildes(pregunta);
        string[] keywords =
        [
            "mision", "fines", "autonomia", "principios", "claustro", "consejo",
            "rector", "vicerrector", "facultad", "decano", "escuela", "recinto",
            "docente", "estudiante", "representacion", "investigacion", "postgrado",
            "extension", "bienestar", "disciplinario", "patrimonio", "gobierno"
        ];

        return keywords.Any(k => consultaSinTildes.Contains(k, StringComparison.Ordinal) &&
                                 pNorm.Contains(k, StringComparison.Ordinal));
    }

    private static string QuitarTildes(string texto)
    {
        string d = texto.ToLowerInvariant().Normalize(System.Text.NormalizationForm.FormD);
        var sb = new System.Text.StringBuilder(d.Length);
        foreach (char c in d)
        {
            if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) !=
                System.Globalization.UnicodeCategory.NonSpacingMark)
            {
                sb.Append(c);
            }
        }

        return sb.ToString();
    }
}
