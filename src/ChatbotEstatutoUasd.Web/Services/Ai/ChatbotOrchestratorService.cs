using ChatbotEstatutoUasd.Web.Data;
using ChatbotEstatutoUasd.Web.Models;
using ChatbotEstatutoUasd.Web.Services.Rag;
using Microsoft.Extensions.Options;

namespace ChatbotEstatutoUasd.Web.Services.Ai;

/// <summary>
/// Orquestador central del chatbot: valida la consulta, gestiona contexto conversacional,
/// ejecuta la búsqueda RAG sobre el Estatuto Orgánico, invoca el proveedor de IA activo
/// con respaldo automático local anti-alucinación y persiste el historial en SQLite.
/// </summary>
public sealed class ChatbotOrchestratorService
{
    private readonly EstatutoRagService _rag;
    private readonly SpanishTextProcessor _nlp;
    private readonly SuggestedQuestionsCatalog _catalog;
    private readonly ChatHistoryRepository _history;
    private readonly IReadOnlyList<IAiChatProvider> _remoteProviders;
    private readonly LocalRagFallbackProvider _localFallback;
    private readonly AiOptions _options;
    private readonly ILogger<ChatbotOrchestratorService> _logger;

    public ChatbotOrchestratorService(
        EstatutoRagService rag,
        SpanishTextProcessor nlp,
        SuggestedQuestionsCatalog catalog,
        ChatHistoryRepository history,
        IEnumerable<IAiChatProvider> providers,
        LocalRagFallbackProvider localFallback,
        IOptions<AiOptions> options,
        ILogger<ChatbotOrchestratorService> logger)
    {
        _rag = rag;
        _nlp = nlp;
        _catalog = catalog;
        _history = history;
        _remoteProviders = providers.Where(p => p is not LocalRagFallbackProvider).ToList();
        _localFallback = localFallback;
        _options = options.Value;
        _logger = logger;
    }

    public (string ProveedorPreferido, string MotorActivo, bool UsaApiExterna) ObtenerEstadoMotor()
    {
        IAiChatProvider? activo = SeleccionarProveedorConfigurado();
        return activo is not null
            ? (activo.NombreProveedor, activo.NombreMotor, true)
            : ("Local", _localFallback.NombreMotor, false);
    }

    public async Task<ChatResponse> ProcesarPreguntaAsync(
        ChatRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request is null || string.IsNullOrWhiteSpace(request.Pregunta))
        {
            throw new ArgumentException("La pregunta no puede estar vacía.", nameof(request));
        }

        string pregunta = request.Pregunta.Trim();
        if (pregunta.Length > 1000)
        {
            pregunta = pregunta[..1000];
        }

        string conversacionId = _history.CrearOCargarConversacion(request.ConversacionId, pregunta);
        ConversacionDetalleDto? detallePrevio = _history.ObtenerConversacion(conversacionId);
        List<AiHistoryTurn> historialReciente = detallePrevio?.Mensajes
            .Select(m => new AiHistoryTurn(m.Rol, m.Contenido))
            .ToList() ?? [];

        string? ultimaPreguntaUsuario = detallePrevio?.Mensajes
            .LastOrDefault(m => m.Rol.Equals("user", StringComparison.OrdinalIgnoreCase))
            ?.Contenido;

        // Guardar mensaje del usuario
        _history.GuardarMensaje(conversacionId, "user", pregunta, null, []);

        // 1. Manejo cordial de saludos o solicitudes de ayuda
        if (_nlp.EsSaludoOAyuda(pregunta))
        {
            string saludoResp =
                "¡Hola! Soy el **Asistente Virtual del Estatuto Orgánico de la UASD**.\n\n" +
                "Puedo responder consultas fundamentadas exclusivamente en el texto oficial del Estatuto Orgánico sobre:\n" +
                "- Misión, visión, principios, fines y autonomía universitaria.\n" +
                "- Organismos de gobierno (Claustro Mayor, Claustro Menor, Consejo Universitario, Rectoría y Vicerrectorías).\n" +
                "- Facultades, Escuelas, Recintos, Centros y Subcentros.\n" +
                "- Derechos y deberes del personal docente y de los estudiantes, investigación, postgrado, extensión, bienestar y patrimonio.\n\n" +
                "Escribe tu pregunta o selecciona cualquiera de las **preguntas sugeridas** del panel.";

            IReadOnlyList<string> sugeridas = _catalog.ObtenerCatalogo().Destacadas.Take(3).ToList();
            _history.GuardarMensaje(conversacionId, "assistant", saludoResp, "Asistente Conversacional", []);

            return new ChatResponse(
                conversacionId,
                saludoResp,
                "Asistente Conversacional",
                false,
                [],
                sugeridas,
                DateTime.UtcNow);
        }

        // 2. Recuperación inteligente (RAG) sobre el Estatuto Orgánico
        int maxDocs = Math.Clamp(_options.MaxContextArticles, 3, 10);
        IReadOnlyList<ResultadoBusquedaRag> hallazgos =
            _rag.Buscar(pregunta, maxDocs, ultimaPreguntaUsuario);

        if (!_rag.EsConsultaRelevante(hallazgos))
        {
            string fueraAlcanceResp =
                "No dispongo de información suficiente en el **Estatuto Orgánico de la UASD** para responder esa consulta, " +
                "ya que el tema solicitado no se encuentra contemplado en dicho documento oficial.\n\n" +
                "Para evitar respuestas inventadas o ajenas al marco normativo institucional, te invito a reformular tu pregunta " +
                "sobre la organización, autoridades, docentes, estudiantes, patrimonio o principios de la UASD, o a elegir una de las preguntas sugeridas.";

            IReadOnlyList<string> sugeridas = _catalog.ObtenerCatalogo().Destacadas.Take(3).ToList();
            _history.GuardarMensaje(conversacionId, "assistant", fueraAlcanceResp, "Control de Alcance RAG", []);

            return new ChatResponse(
                conversacionId,
                fueraAlcanceResp,
                "Control de Alcance RAG",
                true,
                [],
                sugeridas,
                DateTime.UtcNow);
        }

        // 3. Generación con IA (proveedor configurado) o respaldo RAG local automático
        var genRequest = new AiGenerationRequest(pregunta, hallazgos, historialReciente);
        (string respuestaTexto, string motorUsado) = await GenerarConRespaldoAsync(genRequest, cancellationToken);

        List<FuenteArticuloDto> fuentes = hallazgos
            .Select(h => new FuenteArticuloDto(
                h.Articulo.Id,
                h.Articulo.NumeroArticulo,
                h.Articulo.Etiqueta,
                h.Articulo.Titulo,
                h.Articulo.Capitulo,
                h.Articulo.PaginaInicio,
                h.Articulo.PaginaFin,
                h.Puntaje,
                h.FragmentoDestacado))
            .ToList();

        _history.GuardarMensaje(conversacionId, "assistant", respuestaTexto, motorUsado, fuentes);

        IReadOnlyList<string> relacionadas = _catalog.SugerirRelacionadas(pregunta, 3);

        return new ChatResponse(
            conversacionId,
            respuestaTexto,
            motorUsado,
            false,
            fuentes,
            relacionadas,
            DateTime.UtcNow);
    }

    private async Task<(string Respuesta, string MotorUsado)> GenerarConRespaldoAsync(
        AiGenerationRequest genRequest,
        CancellationToken cancellationToken)
    {
        IAiChatProvider? proveedor = SeleccionarProveedorConfigurado();
        if (proveedor is not null)
        {
            try
            {
                string respuestaIa = await proveedor.GenerarRespuestaAsync(genRequest, cancellationToken);
                return (respuestaIa, proveedor.NombreMotor);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                _logger.LogWarning(
                    ex,
                    "Fallo al consultar el proveedor externo {Proveedor}; activando respaldo RAG local.",
                    proveedor.NombreProveedor);

                string fallback = await _localFallback.GenerarRespuestaAsync(genRequest, cancellationToken);
                return (fallback, $"{_localFallback.NombreMotor} (Respaldo)");
            }
        }

        string localAnswer = await _localFallback.GenerarRespuestaAsync(genRequest, cancellationToken);
        return (localAnswer, _localFallback.NombreMotor);
    }

    private IAiChatProvider? SeleccionarProveedorConfigurado()
    {
        string deseado = (_options.Provider ?? "Gemini").Trim();
        if (deseado.Equals("Local", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        IAiChatProvider? preferido = _remoteProviders.FirstOrDefault(
            p => p.NombreProveedor.Equals(deseado, StringComparison.OrdinalIgnoreCase) && p.EstaConfigurado);

        if (preferido is not null)
        {
            return preferido;
        }

        // Si el preferido no tiene clave configurada, intentar con cualquier otro proveedor externo que sí tenga clave
        return _remoteProviders.FirstOrDefault(p => p.EstaConfigurado);
    }
}
