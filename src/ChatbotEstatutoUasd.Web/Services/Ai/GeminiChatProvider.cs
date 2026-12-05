using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using ChatbotEstatutoUasd.Web.Models;
using Microsoft.Extensions.Options;

namespace ChatbotEstatutoUasd.Web.Services.Ai;

/// <summary>
/// Proveedor de Inteligencia Artificial conectado a la API REST de Google Gemini.
/// </summary>
public sealed class GeminiChatProvider : IAiChatProvider
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly AiOptions _options;

    public GeminiChatProvider(IHttpClientFactory httpClientFactory, IOptions<AiOptions> options)
    {
        _httpClientFactory = httpClientFactory;
        _options = options.Value;
    }

    public string NombreProveedor => "Gemini";

    private string ModeloPrincipal => string.IsNullOrWhiteSpace(_options.GeminiModel)
        ? "gemini-3.5-flash"
        : _options.GeminiModel.Trim();

    public string NombreMotor => $"Google Gemini ({ModeloPrincipal}) + RAG";

    public bool EstaConfigurado => !string.IsNullOrWhiteSpace(_options.GeminiApiKey);

    public async Task<string> GenerarRespuestaAsync(
        AiGenerationRequest request,
        CancellationToken cancellationToken)
    {
        if (!EstaConfigurado)
        {
            throw new InvalidOperationException("GEMINI_API_KEY no está configurada.");
        }

        List<object> contents = [];
        foreach (AiHistoryTurn turn in request.HistorialReciente.TakeLast(6))
        {
            string role = turn.Rol.Equals("assistant", StringComparison.OrdinalIgnoreCase)
                ? "model"
                : "user";
            contents.Add(new
            {
                role,
                parts = new[] { new { text = turn.Contenido } }
            });
        }

        contents.Add(new
        {
            role = "user",
            parts = new[] { new { text = EstatutoPromptBuilder.ConstruirPromptConContexto(request) } }
        });

        var payload = new
        {
            systemInstruction = new
            {
                parts = new[] { new { text = EstatutoPromptBuilder.SystemInstruction } }
            },
            contents,
            generationConfig = new
            {
                temperature = _options.Temperature,
                maxOutputTokens = 2048
            }
        };

        string primary = ModeloPrincipal;
        string[] modelosAIntentar = primary.Equals("gemini-3.5-flash-lite", StringComparison.OrdinalIgnoreCase)
            ? [primary]
            : [primary, "gemini-3.5-flash-lite"];

        Exception? ultimoError = null;
        HttpClient client = _httpClientFactory.CreateClient("AiProvider");

        foreach (string model in modelosAIntentar)
        {
            string url =
                $"https://generativelanguage.googleapis.com/v1beta/models/{Uri.EscapeDataString(model)}:generateContent?key={Uri.EscapeDataString(_options.GeminiApiKey.Trim())}";

            using HttpResponseMessage response = await client.PostAsJsonAsync(url, payload, cancellationToken);
            string raw = await response.Content.ReadAsStringAsync(cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                ultimoError = new HttpRequestException(
                    $"Google Gemini ({model}) devolvió HTTP {(int)response.StatusCode}: {Truncate(raw, 280)}");

                if (response.StatusCode is HttpStatusCode.TooManyRequests
                    or HttpStatusCode.ServiceUnavailable
                    or HttpStatusCode.NotFound)
                {
                    continue;
                }

                throw ultimoError;
            }

            string? extracted = ExtraerTextoSinThought(raw);
            if (!string.IsNullOrWhiteSpace(extracted))
            {
                return extracted;
            }

            ultimoError = new InvalidOperationException(
                $"Google Gemini ({model}) no retornó contenido textual en la respuesta.");
        }

        throw ultimoError ?? new InvalidOperationException("Google Gemini no retornó respuesta.");
    }

    private static string? ExtraerTextoSinThought(string rawJson)
    {
        using JsonDocument doc = JsonDocument.Parse(rawJson);
        if (!doc.RootElement.TryGetProperty("candidates", out JsonElement candidates) ||
            candidates.GetArrayLength() == 0)
        {
            return null;
        }

        JsonElement first = candidates[0];
        if (!first.TryGetProperty("content", out JsonElement content) ||
            !content.TryGetProperty("parts", out JsonElement parts))
        {
            return null;
        }

        StringBuilder sb = new();
        foreach (JsonElement part in parts.EnumerateArray())
        {
            if (part.TryGetProperty("thought", out JsonElement thoughtEl) &&
                thoughtEl.ValueKind == JsonValueKind.True)
            {
                continue;
            }

            if (part.TryGetProperty("text", out JsonElement textEl))
            {
                string? chunk = textEl.GetString();
                if (!string.IsNullOrWhiteSpace(chunk))
                {
                    sb.Append(chunk);
                }
            }
        }

        return sb.Length > 0 ? sb.ToString().Trim() : null;
    }

    private static string Truncate(string s, int max) =>
        s.Length <= max ? s : s[..max];
}
