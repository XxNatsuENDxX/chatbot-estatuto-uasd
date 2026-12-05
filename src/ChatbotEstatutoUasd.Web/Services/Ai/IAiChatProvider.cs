using System.Text;
using ChatbotEstatutoUasd.Web.Models;

namespace ChatbotEstatutoUasd.Web.Services.Ai;

/// <summary>
/// Turno previo de conversación enviado como contexto al modelo de lenguaje.
/// </summary>
public sealed record AiHistoryTurn(string Rol, string Contenido);

/// <summary>
/// Solicitud de generación grounded enviada a un proveedor de Inteligencia Artificial.
/// </summary>
public sealed record AiGenerationRequest(
    string PreguntaUsuario,
    IReadOnlyList<ResultadoBusquedaRag> ArticulosContexto,
    IReadOnlyList<AiHistoryTurn> HistorialReciente);

/// <summary>
/// Contrato común para proveedores de generación de respuestas (Gemini, OpenAI, Groq, Local).
/// </summary>
public interface IAiChatProvider
{
    string NombreProveedor { get; }
    string NombreMotor { get; }
    bool EstaConfigurado { get; }

    Task<string> GenerarRespuestaAsync(AiGenerationRequest request, CancellationToken cancellationToken);
}

/// <summary>
/// Instrucciones del sistema y constructor de contexto RAG compartido por todos los proveedores.
/// Garantiza respuestas breves, coherentes y estrictamente fundamentadas en el Estatuto Orgánico de la UASD.
/// </summary>
public static class EstatutoPromptBuilder
{
    public const string SystemInstruction = """
        Eres el Asistente Oficial de Consulta del Estatuto Orgánico de la Universidad Autónoma de Santo Domingo (UASD).
        Reglas estrictas de cumplimiento obligatorio:
        1. Responde EXCLUSIVAMENTE con base en los fragmentos oficiales del Estatuto Orgánico de la UASD proporcionados en el contexto.
        2. Cita explícitamente los artículos y capítulos utilizados (ejemplo: "Según el Artículo 7..." o "(Artículo 32, Capítulo V)").
        3. Presenta la respuesta de forma clara, breve, coherente y bien estructurada (usa viñetas cuando enumeres atribuciones, derechos, deberes o integrantes).
        4. NUNCA inventes artículos, números, requisitos ni información externa que no aparezca literalmente o se deduzca directamente del contexto suministrado.
        5. Si los fragmentos proporcionados no contienen suficiente información para responder parte o la totalidad de la pregunta, indícalo con honestidad y transparencia.
        6. Responde siempre en español formal, amable y académico.
        """;

    public static string ConstruirPromptConContexto(AiGenerationRequest request)
    {
        StringBuilder sb = new();
        sb.AppendLine("FRAGMENTOS OFICIALES DEL ESTATUTO ORGÁNICO DE LA UASD:");
        sb.AppendLine("------------------------------------------------------");

        foreach (ResultadoBusquedaRag res in request.ArticulosContexto)
        {
            EstatutoArticulo art = res.Articulo;
            sb.Append('[')
                .Append(art.Etiqueta)
                .Append(" | ")
                .Append(art.Capitulo)
                .Append(" | Pág. ")
                .Append(art.PaginaInicio);

            if (art.PaginaFin > art.PaginaInicio)
            {
                sb.Append('-').Append(art.PaginaFin);
            }

            sb.AppendLine("]");
            sb.AppendLine(art.Texto);
            sb.AppendLine();
        }

        sb.AppendLine("------------------------------------------------------");
        sb.Append("PREGUNTA DEL USUARIO: ").AppendLine(request.PreguntaUsuario);
        sb.AppendLine("Responde de manera clara, precisa y fundamentada citando los artículos correspondientes.");

        return sb.ToString();
    }
}
