using System.Text.Json;
using ChatbotEstatutoUasd.Web.Data;
using ChatbotEstatutoUasd.Web.Endpoints;
using ChatbotEstatutoUasd.Web.Models;
using ChatbotEstatutoUasd.Web.Services.Ai;
using ChatbotEstatutoUasd.Web.Services.Rag;
using Microsoft.AspNetCore.Diagnostics;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

// Cargar variables desde archivo .env local (si existe) sin sobrescribir variables del entorno del sistema
CargarArchivoEnv(builder.Environment.ContentRootPath);

Dictionary<string, string?> envOverrides = new(StringComparer.OrdinalIgnoreCase);
MapEnv("AI_PROVIDER", "Ai:Provider", envOverrides);
MapEnv("GEMINI_API_KEY", "Ai:GeminiApiKey", envOverrides);
MapEnv("GEMINI_MODEL", "Ai:GeminiModel", envOverrides);
MapEnv("OPENAI_API_KEY", "Ai:OpenAiApiKey", envOverrides);
MapEnv("OPENAI_MODEL", "Ai:OpenAiModel", envOverrides);
MapEnv("GROQ_API_KEY", "Ai:GroqApiKey", envOverrides);
MapEnv("GROQ_MODEL", "Ai:GroqModel", envOverrides);

if (envOverrides.Count > 0)
{
    builder.Configuration.AddInMemoryCollection(envOverrides);
}

builder.Services.Configure<AiOptions>(builder.Configuration.GetSection(AiOptions.SectionName));
builder.Services.ConfigureHttpJsonOptions(opts =>
{
    opts.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
});

builder.Services.AddHttpClient("AiProvider", client =>
{
    client.Timeout = TimeSpan.FromSeconds(30);
});

// Registro de servicios del dominio RAG, IA y persistencia SQLite
builder.Services.AddSingleton<SpanishTextProcessor>();
builder.Services.AddSingleton<EstatutoKnowledgeBase>();
builder.Services.AddSingleton<EstatutoRagService>();
builder.Services.AddSingleton<SuggestedQuestionsCatalog>();

builder.Services.AddSingleton(sp =>
{
    string rawConn = builder.Configuration.GetSection("Database")["ConnectionString"]
                     ?? "Data Source=Data/chatbot-uasd.db";

    // Resolver rutas relativas respecto al ContentRootPath
    const string prefix = "Data Source=";
    if (rawConn.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
    {
        string pathPart = rawConn[prefix.Length..].Trim();
        if (!Path.IsPathRooted(pathPart) && pathPart != ":memory:")
        {
            rawConn = $"{prefix}{Path.Combine(builder.Environment.ContentRootPath, pathPart)}";
        }
    }

    return new ChatHistoryRepository(rawConn);
});

builder.Services.AddSingleton<LocalRagFallbackProvider>();
builder.Services.AddSingleton<IAiChatProvider, GeminiChatProvider>();
builder.Services.AddSingleton<IAiChatProvider>(sp => new OpenAiCompatibleChatProvider(
    sp.GetRequiredService<IHttpClientFactory>(),
    sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<AiOptions>>(),
    esGroq: false));
builder.Services.AddSingleton<IAiChatProvider>(sp => new OpenAiCompatibleChatProvider(
    sp.GetRequiredService<IHttpClientFactory>(),
    sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<AiOptions>>(),
    esGroq: true));
builder.Services.AddSingleton<ChatbotOrchestratorService>();

WebApplication app = builder.Build();

// Manejo global de excepciones con respuesta JSON limpia en /api/*
app.UseExceptionHandler(errApp =>
{
    errApp.Run(async context =>
    {
        IExceptionHandlerFeature? feat = context.Features.Get<IExceptionHandlerFeature>();
        if (context.Request.Path.StartsWithSegments("/api"))
        {
            context.Response.StatusCode = feat?.Error is ArgumentException ? 400 : 500;
            context.Response.ContentType = "application/json; charset=utf-8";
            await context.Response.WriteAsJsonAsync(new
            {
                error = feat?.Error is ArgumentException argEx
                    ? argEx.Message
                    : "Ocurrió un error interno al procesar la solicitud."
            });
        }
        else
        {
            context.Response.StatusCode = 500;
        }
    });
});

app.UseDefaultFiles();
app.UseStaticFiles();

app.MapChatbotEndpoints();

// Asegurar que el índice del Estatuto esté cargado al arrancar
_ = app.Services.GetRequiredService<EstatutoKnowledgeBase>();

app.Run();

static void CargarArchivoEnv(string contentRoot)
{
    string[] candidatos =
    [
        Path.Combine(contentRoot, ".env"),
        Path.GetFullPath(Path.Combine(contentRoot, "..", "..", ".env"))
    ];

    foreach (string envPath in candidatos)
    {
        if (!File.Exists(envPath))
        {
            continue;
        }

        foreach (string rawLine in File.ReadAllLines(envPath))
        {
            string line = rawLine.Trim();
            if (string.IsNullOrEmpty(line) || line.StartsWith('#'))
            {
                continue;
            }

            int eqIdx = line.IndexOf('=');
            if (eqIdx <= 0)
            {
                continue;
            }

            string key = line[..eqIdx].Trim();
            string val = line[(eqIdx + 1)..].Trim().Trim('"').Trim('\'');

            if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable(key)))
            {
                Environment.SetEnvironmentVariable(key, val);
            }
        }
    }
}

static void MapEnv(string envVar, string configKey, Dictionary<string, string?> target)
{
    string? val = Environment.GetEnvironmentVariable(envVar);
    if (!string.IsNullOrWhiteSpace(val))
    {
        target[configKey] = val;
    }
}

public partial class Program;
