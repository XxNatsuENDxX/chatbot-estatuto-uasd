using ChatbotEstatutoUasd.Web.Models;
using ChatbotEstatutoUasd.Web.Services.Pdf;
using ChatbotEstatutoUasd.Web.Services.Rag;

namespace ChatbotEstatutoUasd.Tests;

public sealed class EstatutoExtractionAndRagTests
{
    private static string ResolveWebDataPath(string fileName)
    {
        string path = Path.Combine(AppContext.BaseDirectory, "Data", fileName);
        if (File.Exists(path))
        {
            return path;
        }

        return Path.GetFullPath(Path.Combine(
            AppContext.BaseDirectory,
            "..", "..", "..", "..", "..",
            "src", "ChatbotEstatutoUasd.Web", "Data", fileName));
    }

    private static (EstatutoKnowledgeBase Kb, EstatutoRagService Rag) CreateRag()
    {
        string jsonPath = ResolveWebDataPath("estatuto-conocimiento.json");
        string pdfPath = ResolveWebDataPath("ESTATUTO-ORGANICO-UASD.pdf");
        var kb = new EstatutoKnowledgeBase(jsonPath, pdfPath);
        var nlp = new SpanishTextProcessor();
        var rag = new EstatutoRagService(kb, nlp);
        return (kb, rag);
    }

    [Fact]
    public void ExtractorPdf_ExtraeTodasLasPaginasYArticulosConTildesLimpias()
    {
        string pdfPath = ResolveWebDataPath("ESTATUTO-ORGANICO-UASD.pdf");
        var extractor = new PdfEstatutoExtractor();
        IReadOnlyList<PaginaExtraida> paginas = extractor.ExtraerPaginas(pdfPath);

        Assert.Equal(113, paginas.Count);

        var parser = new EstatutoParser();
        DocumentoEstatuto doc = parser.Parsear(paginas);

        Assert.True(doc.TotalArticulos >= 200);
        EstatutoArticulo? art1 = doc.Articulos.FirstOrDefault(a => a.NumeroArticulo == 1);
        Assert.NotNull(art1);
        Assert.Contains("Universidad Autónoma de Santo Domingo", art1!.Texto);
        Assert.Contains("1538", art1.Texto);
        Assert.DoesNotContain("Universi dad", art1.Texto);
    }

    [Fact]
    public void CatalogoSugeridas_ContieneExactamenteLas35PreguntasDelEnunciado()
    {
        var catalog = new SuggestedQuestionsCatalog();
        PreguntasSugeridasResponse res = catalog.ObtenerCatalogo();

        Assert.Equal(35, res.TotalPreguntas);
        Assert.Equal(35, catalog.ObtenerTodas().Count);
        Assert.Equal(6, res.Destacadas.Count);
    }

    [Fact]
    public void MotorRag_TodasLas35PreguntasSugeridasSuperanElUmbralDeRelevancia()
    {
        (_, EstatutoRagService rag) = CreateRag();
        var catalog = new SuggestedQuestionsCatalog();

        foreach (string pregunta in catalog.ObtenerTodas())
        {
            IReadOnlyList<ResultadoBusquedaRag> resultados = rag.Buscar(pregunta, 5);
            Assert.True(
                rag.EsConsultaRelevante(resultados),
                $"La pregunta sugerida '{pregunta}' no superó el umbral de relevancia (puntaje={(resultados.Count > 0 ? resultados[0].Puntaje : 0)}).");
        }
    }

    [Theory]
    [InlineData("¿Qué es la Universidad Autónoma de Santo Domingo?", 1)]
    [InlineData("¿Cuál es la misión de la UASD?", 7)]
    [InlineData("¿Qué es el Consejo Universitario?", 32)]
    [InlineData("¿Cuáles son las funciones del Rector?", 38)]
    [InlineData("¿Qué establece el Estatuto sobre la representación estudiantil?", 104)]
    public void MotorRag_RecuperaArticulosEsperadosParaPreguntasClave(string pregunta, int articuloEsperado)
    {
        (_, EstatutoRagService rag) = CreateRag();
        IReadOnlyList<ResultadoBusquedaRag> resultados = rag.Buscar(pregunta, 5);

        Assert.NotEmpty(resultados);
        Assert.Contains(resultados, r => r.Articulo.NumeroArticulo == articuloEsperado);
    }

    [Theory]
    [InlineData("¿Cuál es la receta del mangú con los tres golpes?")]
    [InlineData("¿Quién ganó la Copa Mundial de Fútbol en 2022?")]
    [InlineData("¿Cómo instalar Docker en Ubuntu Linux?")]
    public void MotorRag_RechazaPreguntasFueraDeAlcanceDelEstatuto(string preguntaAjena)
    {
        (_, EstatutoRagService rag) = CreateRag();
        IReadOnlyList<ResultadoBusquedaRag> resultados = rag.Buscar(preguntaAjena, 5);

        Assert.False(
            rag.EsConsultaRelevante(resultados),
            $"La consulta ajena '{preguntaAjena}' superó indebidamente el umbral.");
    }

    [Fact]
    public void MotorRag_BuscaCorrectamentePorNumeroDeArticuloExplicito()
    {
        (_, EstatutoRagService rag) = CreateRag();
        IReadOnlyList<ResultadoBusquedaRag> resultados = rag.Buscar("¿Qué dice el Artículo 145?", 3);

        Assert.NotEmpty(resultados);
        Assert.Equal(145, resultados[0].Articulo.NumeroArticulo);
    }
}
