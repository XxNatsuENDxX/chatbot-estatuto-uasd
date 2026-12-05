namespace ChatbotEstatutoUasd.Web.Models;

public sealed record ChatRequest(
    string Pregunta,
    string? ConversacionId = null);

public sealed record FuenteArticuloDto(
    string Id,
    int? NumeroArticulo,
    string Etiqueta,
    string Titulo,
    string Capitulo,
    int PaginaInicio,
    int PaginaFin,
    double PuntajeRelevancia,
    string Fragmento);

public sealed record ChatResponse(
    string ConversacionId,
    string Respuesta,
    string MotorUsado,
    bool EsFueraDeAlcance,
    IReadOnlyList<FuenteArticuloDto> Fuentes,
    IReadOnlyList<string> PreguntasRelacionadas,
    DateTime FechaUtc);

public sealed record MensajeDto(
    long Id,
    string Rol,
    string Contenido,
    string? MotorUsado,
    IReadOnlyList<FuenteArticuloDto> Fuentes,
    DateTime FechaUtc);

public sealed record ConversacionResumenDto(
    string Id,
    string Titulo,
    DateTime FechaCreacionUtc,
    DateTime FechaActualizacionUtc,
    int TotalMensajes);

public sealed record ConversacionDetalleDto(
    string Id,
    string Titulo,
    DateTime FechaCreacionUtc,
    DateTime FechaActualizacionUtc,
    IReadOnlyList<MensajeDto> Mensajes);

public sealed record PreguntaSugeridaCategoriaDto(
    string Id,
    string Nombre,
    IReadOnlyList<string> Preguntas);

public sealed record PreguntasSugeridasResponse(
    int TotalPreguntas,
    IReadOnlyList<string> Destacadas,
    IReadOnlyList<PreguntaSugeridaCategoriaDto> Categorias);
