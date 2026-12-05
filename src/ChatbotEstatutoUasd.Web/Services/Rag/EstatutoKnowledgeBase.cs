using System.Text.Json;
using ChatbotEstatutoUasd.Web.Models;
using ChatbotEstatutoUasd.Web.Services.Pdf;

namespace ChatbotEstatutoUasd.Web.Services.Rag;

/// <summary>
/// Administra en memoria la base de conocimiento oficial del Estatuto Orgánico de la UASD.
/// Carga el índice estructurado JSON y, si no existiera, lo regenera directamente desde el PDF oficial.
/// </summary>
public sealed class EstatutoKnowledgeBase
{
    private readonly DocumentoEstatuto _documento;
    private readonly Dictionary<int, List<EstatutoArticulo>> _porNumeroArticulo;

    public EstatutoKnowledgeBase(IWebHostEnvironment env, ILogger<EstatutoKnowledgeBase> logger)
        : this(
            Path.Combine(env.ContentRootPath, "Data", "estatuto-conocimiento.json"),
            Path.Combine(env.ContentRootPath, "Data", "ESTATUTO-ORGANICO-UASD.pdf"),
            logger)
    {
    }

    public EstatutoKnowledgeBase(
        string jsonPath,
        string pdfPath,
        ILogger<EstatutoKnowledgeBase>? logger = null)
    {
        if (File.Exists(jsonPath))
        {
            string raw = File.ReadAllText(jsonPath);
            _documento = JsonSerializer.Deserialize<DocumentoEstatuto>(raw, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            }) ?? throw new InvalidOperationException("El archivo estatuto-conocimiento.json está vacío o corrupto.");

            logger?.LogInformation(
                "Base de conocimiento cargada desde JSON: {Total} entradas en {Paginas} páginas.",
                _documento.TotalArticulos,
                _documento.TotalPaginas);
        }
        else if (File.Exists(pdfPath))
        {
            logger?.LogInformation("Extrayendo base de conocimiento directamente desde el PDF oficial: {PdfPath}", pdfPath);
            var extractor = new PdfEstatutoExtractor();
            IReadOnlyList<PaginaExtraida> paginas = extractor.ExtraerPaginas(pdfPath);
            var parser = new EstatutoParser();
            _documento = parser.Parsear(paginas);

            Directory.CreateDirectory(Path.GetDirectoryName(jsonPath)!);
            File.WriteAllText(jsonPath, JsonSerializer.Serialize(_documento, new JsonSerializerOptions
            {
                WriteIndented = true
            }));
        }
        else
        {
            throw new FileNotFoundException(
                "No se encontró ni estatuto-conocimiento.json ni ESTATUTO-ORGANICO-UASD.pdf.",
                pdfPath);
        }

        _porNumeroArticulo = _documento.Articulos
            .Where(a => a.NumeroArticulo.HasValue)
            .GroupBy(a => a.NumeroArticulo!.Value)
            .ToDictionary(g => g.Key, g => g.ToList());
    }

    public DocumentoEstatuto Documento => _documento;

    public IReadOnlyList<EstatutoArticulo> Articulos => _documento.Articulos;

    public EstatutoArticulo? ObtenerPorNumero(int numeroArticulo)
    {
        return _porNumeroArticulo.TryGetValue(numeroArticulo, out List<EstatutoArticulo>? list)
            ? list.FirstOrDefault()
            : null;
    }

    public EstatutoArticulo? ObtenerPorId(string id)
    {
        return _documento.Articulos.FirstOrDefault(
            a => a.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
    }
}
