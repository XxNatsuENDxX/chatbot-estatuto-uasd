using System.Text;
using System.Text.RegularExpressions;
using ChatbotEstatutoUasd.Web.Models;
using ChatbotEstatutoUasd.Web.Services.Rag;

namespace ChatbotEstatutoUasd.Web.Services.Ai;

/// <summary>
/// Motor RAG local extractivo que sintetiza respuestas claras, breves y estrictamente
/// fundamentadas en los artículos recuperados del Estatuto Orgánico cuando no hay API key externa
/// o el proveedor externo no está disponible.
/// </summary>
public sealed partial class LocalRagFallbackProvider : IAiChatProvider
{
    private readonly SpanishTextProcessor _nlp;

    public LocalRagFallbackProvider(SpanishTextProcessor nlp)
    {
        _nlp = nlp;
    }

    public string NombreProveedor => "Local";

    public string NombreMotor => "Motor RAG Local (Estatuto UASD)";

    public bool EstaConfigurado => true;

    public Task<string> GenerarRespuestaAsync(
        AiGenerationRequest request,
        CancellationToken cancellationToken)
    {
        if (request.ArticulosContexto.Count == 0)
        {
            return Task.FromResult(
                "No encontré disposiciones en el Estatuto Orgánico de la UASD suficientes para responder esta consulta.");
        }

        (List<string> queryTerms, _) = _nlp.ExpandirConsulta(request.PreguntaUsuario);
        ResultadoBusquedaRag principal = request.ArticulosContexto[0];
        IReadOnlyList<ResultadoBusquedaRag> secundarios = request.ArticulosContexto.Skip(1).Take(2).ToList();

        StringBuilder sb = new();
        sb.Append("De acuerdo con el **Estatuto Orgánico de la UASD**, especialmente en el **")
            .Append(principal.Articulo.Etiqueta)
            .Append("** (*")
            .Append(principal.Articulo.Capitulo)
            .AppendLine("*):");
        sb.AppendLine();

        // Formatear el texto del artículo principal de forma legible y concisa
        string cuerpoPrincipal = FormatearExtractoConciso(principal.Articulo.Texto, queryTerms, maxChars: 950);
        sb.AppendLine(cuerpoPrincipal);

        if (secundarios.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("**Disposiciones complementarias:**");
            foreach (ResultadoBusquedaRag sec in secundarios)
            {
                string resumen = ExtraerOracionRelevante(sec.Articulo.Texto, queryTerms, maxChars: 340);
                sb.Append("- **")
                    .Append(sec.Articulo.Etiqueta)
                    .Append("** (Pág. ")
                    .Append(sec.Articulo.PaginaInicio)
                    .Append("): ")
                    .AppendLine(resumen);
            }
        }

        sb.AppendLine();
        sb.Append("_Fuente oficial: ")
            .Append(string.Join(" · ", request.ArticulosContexto.Take(3).Select(r => $"{r.Articulo.Etiqueta} (Pág. {r.Articulo.PaginaInicio})")))
            .Append('_');

        return Task.FromResult(sb.ToString());
    }

    private string FormatearExtractoConciso(string texto, List<string> queryTerms, int maxChars)
    {
        string limpio = texto.Trim();

        // Si el artículo contiene incisos ("a) ...", "b) ..."), preservar hasta los primeros incisos relevantes
        if (limpio.Contains("\na)", StringComparison.Ordinal) ||
            limpio.Contains("\n1)", StringComparison.Ordinal))
        {
            string[] lineas = limpio.Split('\n', StringSplitOptions.RemoveEmptyEntries);
            StringBuilder outSb = new();
            foreach (string l in lineas)
            {
                if (outSb.Length + l.Length > maxChars && outSb.Length > 260)
                {
                    outSb.AppendLine("...");
                    break;
                }

                if (IncisoPrefixRegex().IsMatch(l))
                {
                    outSb.Append("- ").AppendLine(l.Trim());
                }
                else
                {
                    outSb.AppendLine(l.Trim());
                }
            }

            return outSb.ToString().Trim();
        }

        if (limpio.Length <= maxChars)
        {
            return limpio;
        }

        return ExtraerOracionRelevante(limpio, queryTerms, maxChars);
    }

    private string ExtraerOracionRelevante(string texto, List<string> queryTerms, int maxChars)
    {
        string plano = texto.Replace('\n', ' ').Trim();
        if (plano.Length <= maxChars)
        {
            return plano;
        }

        string[] oraciones = OracionSplitRegex().Split(plano);
        if (oraciones.Length <= 1)
        {
            return $"{plano[..Math.Min(maxChars, plano.Length)].TrimEnd()}...";
        }

        // Priorizar las oraciones con mayor densidad de términos de la pregunta manteniendo el orden
        var puntuadas = oraciones
            .Select((s, idx) =>
            {
                string norm = _nlp.Normalizar(s);
                int hits = queryTerms.Count(t => norm.Contains(t, StringComparison.Ordinal));
                return new { Index = idx, Texto = s.Trim(), Hits = hits + (idx == 0 ? 1 : 0) };
            })
            .OrderByDescending(x => x.Hits)
            .ThenBy(x => x.Index)
            .ToList();

        List<int> elegidos = [];
        int total = 0;
        foreach (var item in puntuadas)
        {
            if (total + item.Texto.Length + 2 > maxChars && elegidos.Count > 0)
            {
                continue;
            }

            elegidos.Add(item.Index);
            total += item.Texto.Length + 2;
        }

        elegidos.Sort();
        string resultado = string.Join(" ", elegidos.Select(i => oraciones[i].Trim()));
        return resultado.Length <= plano.Length - 20 ? $"{resultado}..." : resultado;
    }

    [GeneratedRegex(@"^(?:[a-z]\)|[0-9]{1,2}\)|[ivx]+\)|P[áa]rrafo\b)", RegexOptions.IgnoreCase)]
    private static partial Regex IncisoPrefixRegex();

    [GeneratedRegex(@"(?<=[\.\;])\s+")]
    private static partial Regex OracionSplitRegex();
}
