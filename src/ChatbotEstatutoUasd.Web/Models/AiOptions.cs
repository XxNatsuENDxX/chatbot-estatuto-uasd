namespace ChatbotEstatutoUasd.Web.Models;

/// <summary>
/// Configuración tipada para los proveedores de Inteligencia Artificial del chatbot.
/// </summary>
public sealed class AiOptions
{
    public const string SectionName = "Ai";

    public string Provider { get; set; } = "Gemini";
    public string GeminiApiKey { get; set; } = string.Empty;
    public string GeminiModel { get; set; } = "gemini-3.5-flash";
    public string OpenAiApiKey { get; set; } = string.Empty;
    public string OpenAiModel { get; set; } = "gpt-4o-mini";
    public string GroqApiKey { get; set; } = string.Empty;
    public string GroqModel { get; set; } = "llama-3.3-70b-versatile";
    public double Temperature { get; set; } = 0.2;
    public int MaxContextArticles { get; set; } = 6;
    public bool UseGeminiEmbeddings { get; set; } = false;
}
