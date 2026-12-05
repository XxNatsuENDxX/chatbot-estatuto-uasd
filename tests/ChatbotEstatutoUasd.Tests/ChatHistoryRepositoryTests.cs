using ChatbotEstatutoUasd.Web.Data;
using ChatbotEstatutoUasd.Web.Models;

namespace ChatbotEstatutoUasd.Tests;

public sealed class ChatHistoryRepositoryTests : IDisposable
{
    private readonly string _dbPath;
    private readonly ChatHistoryRepository _repo;

    public ChatHistoryRepositoryTests()
    {
        _dbPath = Path.Combine(Path.GetTempPath(), $"uasd_hist_test_{Guid.NewGuid():N}.db");
        _repo = new ChatHistoryRepository($"Data Source={_dbPath}");
    }

    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        if (File.Exists(_dbPath))
        {
            File.Delete(_dbPath);
        }
    }

    [Fact]
    public void FlujoCompleto_CrearGuardarListarYEliminarConversacion()
    {
        string id = _repo.CrearOCargarConversacion(null, "¿Qué es el Claustro Mayor?");
        Assert.False(string.IsNullOrWhiteSpace(id));

        List<FuenteArticuloDto> fuentes =
        [
            new FuenteArticuloDto("art-25", 25, "Artículo 25", "Órganos Supremos", "Capítulo IV", 25, 25, 12.5, "Texto")
        ];

        _repo.GuardarMensaje(id, "user", "¿Qué es el Claustro Mayor?", null, []);
        _repo.GuardarMensaje(id, "assistant", "El Claustro Mayor es...", "Motor RAG Local", fuentes);

        IReadOnlyList<ConversacionResumenDto> lista = _repo.ListarConversaciones();
        Assert.Single(lista);
        Assert.Equal(2, lista[0].TotalMensajes);

        ConversacionDetalleDto? detalle = _repo.ObtenerConversacion(id);
        Assert.NotNull(detalle);
        Assert.Equal(2, detalle!.Mensajes.Count);
        Assert.Single(detalle.Mensajes[1].Fuentes);
        Assert.Equal("Artículo 25", detalle.Mensajes[1].Fuentes[0].Etiqueta);

        bool eliminada = _repo.EliminarConversacion(id);
        Assert.True(eliminada);
        Assert.Empty(_repo.ListarConversaciones());
    }
}
