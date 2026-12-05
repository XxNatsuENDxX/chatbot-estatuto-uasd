using ChatbotEstatutoUasd.Web.Data;
using ChatbotEstatutoUasd.Web.Models;
using ChatbotEstatutoUasd.Web.Services.Ai;
using ChatbotEstatutoUasd.Web.Services.Rag;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace ChatbotEstatutoUasd.Tests;

public sealed class ChatbotOrchestratorTests : IDisposable
{
    private readonly string _tempDbPath;
    private readonly ChatbotOrchestratorService _orchestrator;

    public ChatbotOrchestratorTests()
    {
        _tempDbPath = Path.Combine(Path.GetTempPath(), $"uasd_orch_test_{Guid.NewGuid():N}.db");

        string jsonPath = Path.GetFullPath(Path.Combine(
            AppContext.BaseDirectory,
            "..", "..", "..", "..", "..",
            "src", "ChatbotEstatutoUasd.Web", "Data", "estatuto-conocimiento.json"));
        string pdfPath = Path.GetFullPath(Path.Combine(
            AppContext.BaseDirectory,
            "..", "..", "..", "..", "..",
            "src", "ChatbotEstatutoUasd.Web", "Data", "ESTATUTO-ORGANICO-UASD.pdf"));

        var kb = new EstatutoKnowledgeBase(jsonPath, pdfPath);
        var nlp = new SpanishTextProcessor();
        var rag = new EstatutoRagService(kb, nlp);
        var catalog = new SuggestedQuestionsCatalog();
        var history = new ChatHistoryRepository($"Data Source={_tempDbPath}");
        var fallback = new LocalRagFallbackProvider(nlp);
        var opts = Options.Create(new AiOptions { Provider = "Local" });

        _orchestrator = new ChatbotOrchestratorService(
            rag,
            nlp,
            catalog,
            history,
            [],
            fallback,
            opts,
            NullLogger<ChatbotOrchestratorService>.Instance);
    }

    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        if (File.Exists(_tempDbPath))
        {
            File.Delete(_tempDbPath);
        }
    }

    [Fact]
    public async Task ProcesarPregunta_Saludo_DevuelveBienvenidaCordial()
    {
        ChatResponse res = await _orchestrator.ProcesarPreguntaAsync(new ChatRequest("Hola, buenos días"));

        Assert.False(res.EsFueraDeAlcance);
        Assert.Contains("Estatuto Orgánico de la UASD", res.Respuesta);
        Assert.NotEmpty(res.ConversacionId);
        Assert.Equal(3, res.PreguntasRelacionadas.Count);
    }

    [Fact]
    public async Task ProcesarPregunta_ConsultaValida_RespondeConCitasDeArticulos()
    {
        ChatResponse res = await _orchestrator.ProcesarPreguntaAsync(
            new ChatRequest("¿Cuál es la misión de la UASD?"));

        Assert.False(res.EsFueraDeAlcance);
        Assert.NotEmpty(res.Fuentes);
        Assert.Contains("Artículo", res.Respuesta);
        Assert.Contains("Motor RAG Local", res.MotorUsado);
    }

    [Fact]
    public async Task ProcesarPregunta_FueraDeAlcance_NoInventaRespuesta()
    {
        ChatResponse res = await _orchestrator.ProcesarPreguntaAsync(
            new ChatRequest("¿Cómo se prepara una lasaña de pollo?"));

        Assert.True(res.EsFueraDeAlcance);
        Assert.Empty(res.Fuentes);
        Assert.Contains("No dispongo de información suficiente", res.Respuesta);
    }

    [Fact]
    public async Task ProcesarPregunta_SeguimientoMultiTurno_MantieneContextoConversacional()
    {
        ChatResponse primero = await _orchestrator.ProcesarPreguntaAsync(
            new ChatRequest("¿Quiénes integran el Consejo Universitario?"));

        ChatResponse segundo = await _orchestrator.ProcesarPreguntaAsync(
            new ChatRequest("¿Y cuáles son sus atribuciones?", primero.ConversacionId));

        Assert.Equal(primero.ConversacionId, segundo.ConversacionId);
        Assert.False(segundo.EsFueraDeAlcance);
        Assert.NotEmpty(segundo.Fuentes);
    }

    [Fact]
    public async Task ProcesarPregunta_Vacia_LanzaArgumentException()
    {
        await Assert.ThrowsAsync<ArgumentException>(() =>
            _orchestrator.ProcesarPreguntaAsync(new ChatRequest("   ")));
    }
}
