using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ChatbotEstatutoUasd.Web.Models;
using Microsoft.Extensions.Options;

namespace ChatbotEstatutoUasd.Web.Services.Ai;

/// <summary>
/// Proveedor compatible con Chat Completions (soporta OpenAI y Groq).
/// </summary>
public sealed class OpenAiCompatibleChatProvider : IAiChatProvider
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly AiOptions _options;
    private readonly bool _esGroq;

    public OpenAiCompatibleChatProvider(
        IHttpClientFactory httpClientFactory,
        IOptions<AiOptions> options,
        bool esGroq)
    {
        _httpClientFactory = httpClientFactory;
        _options = options.Value;
        _esGroq = esGroq;
    }

    public string NombreProveedor => _esGroq ? "Groq" : "OpenAI";

    private string ApiKey => _esGroq ? _options.GroqApiKey : _options.OpenAiApiKey;

    private string Model => _esGroq
        ? (string.IsNullOrWhiteSpace(_options.GroqModel) ? "llama-3.3-70b-versatile" : _options.GroqModel)
        : (string.IsNullOrWhiteSpace(_options.OpenAiModel) ? "gpt-4o-mini" : _options.OpenAiModel);

    private string EndpointUrl => _esGroq
        ? "https://api.groq.com/openai/v1/chat/completions"
        : "https://api.openai.com/v1/chat/completions";

    public string NombreMotor => $"{NombreProveedor} ({Model}) + RAG";

    public bool EstaConfigurado => !string.IsNullOrWhiteSpace(ApiKey);

    public async Task<string> GenerarRespuestaAsync(
        AiGenerationRequest request,
        CancellationToken cancellationToken)
    {
        if (!EstaConfigurado)
        {
            throw new InvalidOperationException($"{NombreProveedor} API Key no está configurada.");
        }

        List<object> messages =
        [
            new { role = "system", content = EstatutoPromptBuilder.SystemInstruction }
        ];

        foreach (AiHistoryTurn turn in request.HistorialReciente.TakeLast(6))
        {
            string role = turn.Rol.Equals("assistant", StringComparison.OrdinalIgnoreCase)
                ? "assistant"
                : "user";
            messages.Add(new { role, content = turn.Contenido });
        }

        messages.Add(new
        {
            role = "user",
            content = EstatutoPromptBuilder.ConstruirPromptConContexto(request)
        });

        var payload = new
        {
            model = Model.Trim(),
            messages,
            temperature = _options.Temperature,
            max_tokens = 900
        };

        HttpClient client = _httpClientFactory.CreateClient("AiProvider");
        using HttpRequestMessage httpReq = new(HttpMethod.Post, EndpointUrl)
        {
            Content = JsonContent.Create(payload)
        };
        httpReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", ApiKey.Trim());

        using HttpResponseMessage response = await client.SendAsync(httpReq, cancellationToken);
        string raw = await response.Content.ReadAsStringAsync(cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException(
                $"{NombreProveedor} devolvió HTTP {(int)response.StatusCode}: {Truncate(raw, 280)}");
        }

        using JsonDocument doc = JsonDocument.Parse(raw);
        if (doc.RootElement.TryGetProperty("choices", out JsonElement choices) &&
            choices.GetArrayLength() > 0 &&
            choices[0].TryGetProperty("message", out JsonElement msg) &&
            msg.TryGetProperty("content", out JsonElement contentEl))
        {
            string? answer = contentEl.GetString();
            if (!string.IsNullOrWhiteSpace(answer))
            {
                return answer.Trim();
            }
        }

        throw new InvalidOperationException($"{NombreProveedor} no retornó contenido textual.");
    }

    private static string Truncate(string s, int max) =>
        s.Length <= max ? s : s[..max];
}
