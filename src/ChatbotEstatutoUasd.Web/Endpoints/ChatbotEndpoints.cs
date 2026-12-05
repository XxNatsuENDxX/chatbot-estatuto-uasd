using ChatbotEstatutoUasd.Web.Data;
using ChatbotEstatutoUasd.Web.Models;
using ChatbotEstatutoUasd.Web.Services.Ai;
using ChatbotEstatutoUasd.Web.Services.Rag;

namespace ChatbotEstatutoUasd.Web.Endpoints;

/// <summary>
/// Mapeo centralizado de endpoints REST del chatbot y consulta del Estatuto Orgánico.
/// </summary>
public static class ChatbotEndpoints
{
    public static IEndpointRouteBuilder MapChatbotEndpoints(this IEndpointRouteBuilder app)
    {
        RouteGroupBuilder api = app.MapGroup("/api");

        api.MapGet("/health", (
            EstatutoKnowledgeBase kb,
            ChatbotOrchestratorService orchestrator) =>
        {
            (string proveedor, string motorActivo, bool usaApiExterna) = orchestrator.ObtenerEstadoMotor();
            return Results.Ok(new
            {
                estado = "activo",
                servicio = "Chatbot Estatuto Orgánico UASD",
                proveedorPreferido = proveedor,
                motorActivo,
                apiExternaConfigurada = usaApiExterna,
                persistencia = "sqlite",
                totalPaginas = kb.Documento.TotalPaginas,
                totalEntradas = kb.Documento.TotalArticulos,
                totalArticulos = kb.Articulos.Count(a => a.NumeroArticulo.HasValue),
                totalGlosario = kb.Articulos.Count(a => !a.NumeroArticulo.HasValue),
                fuenteOficialUrl = kb.Documento.FuenteOficialUrl
            });
        });

        api.MapPost("/chat", async (
            ChatRequest request,
            ChatbotOrchestratorService orchestrator,
            CancellationToken ct) =>
        {
            if (request is null || string.IsNullOrWhiteSpace(request.Pregunta))
            {
                return Results.BadRequest(new
                {
                    error = "Debes escribir una pregunta antes de enviar."
                });
            }

            ChatResponse response = await orchestrator.ProcesarPreguntaAsync(request, ct);
            return Results.Ok(response);
        });

        api.MapGet("/preguntas-sugeridas", (SuggestedQuestionsCatalog catalog) =>
            Results.Ok(catalog.ObtenerCatalogo()));

        api.MapGet("/conversaciones", (ChatHistoryRepository repo) =>
            Results.Ok(repo.ListarConversaciones()));

        api.MapGet("/conversaciones/{id}", (string id, ChatHistoryRepository repo) =>
        {
            ConversacionDetalleDto? detalle = repo.ObtenerConversacion(id);
            return detalle is null
                ? Results.NotFound(new { error = "Conversación no encontrada." })
                : Results.Ok(detalle);
        });

        api.MapDelete("/conversaciones/{id}", (string id, ChatHistoryRepository repo) =>
        {
            bool eliminada = repo.EliminarConversacion(id);
            return eliminada
                ? Results.NoContent()
                : Results.NotFound(new { error = "Conversación no encontrada." });
        });

        api.MapGet("/estatuto/resumen", (EstatutoKnowledgeBase kb) =>
        {
            DocumentoEstatuto doc = kb.Documento;
            return Results.Ok(new
            {
                doc.FuenteOficialUrl,
                doc.FechaExtraccionUtc,
                doc.TotalPaginas,
                doc.TotalArticulos,
                titulos = doc.Titulos
            });
        });

        api.MapGet("/estatuto/buscar", (
            string? q,
            int? limite,
            EstatutoRagService rag) =>
        {
            if (string.IsNullOrWhiteSpace(q))
            {
                return Results.BadRequest(new { error = "El parámetro de búsqueda 'q' es obligatorio." });
            }

            int max = Math.Clamp(limite ?? 8, 1, 20);
            IReadOnlyList<ResultadoBusquedaRag> resultados = rag.Buscar(q, max);

            return Results.Ok(new
            {
                consulta = q,
                total = resultados.Count,
                resultados = resultados.Select(r => new
                {
                    r.Articulo.Id,
                    r.Articulo.NumeroArticulo,
                    r.Articulo.Etiqueta,
                    r.Articulo.Titulo,
                    r.Articulo.Capitulo,
                    r.Articulo.PaginaInicio,
                    r.Articulo.PaginaFin,
                    r.Puntaje,
                    r.FragmentoDestacado
                })
            });
        });

        api.MapGet("/estatuto/articulo/{idOrNumber}", (string idOrNumber, EstatutoKnowledgeBase kb) =>
        {
            EstatutoArticulo? articulo = int.TryParse(idOrNumber, out int num)
                ? kb.ObtenerPorNumero(num)
                : kb.ObtenerPorId(idOrNumber);

            return articulo is null
                ? Results.NotFound(new { error = $"No se encontró el artículo '{idOrNumber}' en el Estatuto." })
                : Results.Ok(articulo);
        });

        return app;
    }
}
