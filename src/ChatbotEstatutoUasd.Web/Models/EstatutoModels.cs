namespace ChatbotEstatutoUasd.Web.Models;

/// <summary>
/// Representa el texto extraído de una página individual del PDF oficial.
/// </summary>
public sealed record PaginaExtraida(
    int NumeroPagina,
    string Texto);

/// <summary>
/// Representa un artículo o disposición normativa segmentada del Estatuto Orgánico de la UASD.
/// </summary>
public sealed class EstatutoArticulo
{
    public string Id { get; set; } = string.Empty;
    public int? NumeroArticulo { get; set; }
    public string Etiqueta { get; set; } = string.Empty;
    public string Titulo { get; set; } = string.Empty;
    public string Capitulo { get; set; } = string.Empty;
    public string Seccion { get; set; } = string.Empty;
    public string Texto { get; set; } = string.Empty;
    public int PaginaInicio { get; set; }
    public int PaginaFin { get; set; }
}

/// <summary>
/// Metadatos resumidos de un Título del Estatuto Orgánico.
/// </summary>
public sealed class TituloResumen
{
    public string Nombre { get; set; } = string.Empty;
    public int CantidadArticulos { get; set; }
    public int PaginaInicio { get; set; }
    public List<string> Capitulos { get; set; } = [];
}

/// <summary>
/// Base de conocimiento estructurada completa extraída del Estatuto Orgánico de la UASD.
/// </summary>
public sealed class DocumentoEstatuto
{
    public string FuenteOficialUrl { get; set; } =
        "https://postgrado.uasd.edu.do/wp-content/uploads/2024/06/ESTATUTO-ORGANICO-UASD.pdf";

    public DateTime FechaExtraccionUtc { get; set; } = DateTime.UtcNow;
    public int TotalPaginas { get; set; }
    public int TotalArticulos { get; set; }
    public List<TituloResumen> Titulos { get; set; } = [];
    public List<EstatutoArticulo> Articulos { get; set; } = [];
}

/// <summary>
/// Resultado devuelto por el motor RAG tras evaluar relevancia semántica y léxica.
/// </summary>
public sealed class ResultadoBusquedaRag
{
    public required EstatutoArticulo Articulo { get; init; }
    public double Puntaje { get; init; }
    public string FragmentoDestacado { get; init; } = string.Empty;
}
