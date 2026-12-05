using System.Globalization;
using System.Text.Json;
using ChatbotEstatutoUasd.Web.Models;
using Microsoft.Data.Sqlite;

namespace ChatbotEstatutoUasd.Web.Data;

/// <summary>
/// Repositorio SQLite encargado de persistir conversaciones, mensajes y citas de artículos.
/// Todas las consultas utilizan parámetros para garantizar seguridad frente a inyección SQL.
/// </summary>
public sealed class ChatHistoryRepository
{
    private readonly string _connectionString;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public ChatHistoryRepository(string connectionString)
    {
        _connectionString = connectionString;
        AsegurarDirectorioBase();
        InicializarEsquema();
    }

    private void AsegurarDirectorioBase()
    {
        SqliteConnectionStringBuilder builder = new(_connectionString);
        if (!string.IsNullOrWhiteSpace(builder.DataSource) &&
            builder.DataSource != ":memory:")
        {
            string? dir = Path.GetDirectoryName(Path.GetFullPath(builder.DataSource));
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }
        }
    }

    private SqliteConnection AbrirConexion()
    {
        SqliteConnection conn = new(_connectionString);
        conn.Open();

        using SqliteCommand pragma = conn.CreateCommand();
        pragma.CommandText = "PRAGMA foreign_keys = ON;";
        pragma.ExecuteNonQuery();

        return conn;
    }

    private void InicializarEsquema()
    {
        using SqliteConnection conn = AbrirConexion();
        using SqliteCommand cmd = conn.CreateCommand();
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS Conversaciones (
                Id TEXT PRIMARY KEY,
                Titulo TEXT NOT NULL,
                FechaCreacionUtc TEXT NOT NULL,
                FechaActualizacionUtc TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS Mensajes (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                ConversacionId TEXT NOT NULL,
                Rol TEXT NOT NULL,
                Contenido TEXT NOT NULL,
                MotorUsado TEXT NULL,
                FuentesJson TEXT NOT NULL DEFAULT '[]',
                FechaUtc TEXT NOT NULL,
                FOREIGN KEY (ConversacionId) REFERENCES Conversaciones(Id) ON DELETE CASCADE
            );

            CREATE INDEX IF NOT EXISTS IX_Mensajes_ConversacionId
                ON Mensajes (ConversacionId, Id);
            """;
        cmd.ExecuteNonQuery();
    }

    public string CrearOCargarConversacion(string? conversacionId, string primeraPregunta)
    {
        using SqliteConnection conn = AbrirConexion();

        if (!string.IsNullOrWhiteSpace(conversacionId))
        {
            using SqliteCommand check = conn.CreateCommand();
            check.CommandText = "SELECT COUNT(1) FROM Conversaciones WHERE Id = @id;";
            check.Parameters.AddWithValue("@id", conversacionId);
            long count = Convert.ToInt64(check.ExecuteScalar(), CultureInfo.InvariantCulture);
            if (count > 0)
            {
                return conversacionId;
            }
        }

        string nuevoId = string.IsNullOrWhiteSpace(conversacionId)
            ? Guid.NewGuid().ToString("N")[..12]
            : conversacionId;

        string titulo = GenerarTitulo(primeraPregunta);
        string ahora = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture);

        using SqliteCommand insert = conn.CreateCommand();
        insert.CommandText = """
            INSERT INTO Conversaciones (Id, Titulo, FechaCreacionUtc, FechaActualizacionUtc)
            VALUES (@id, @titulo, @creacion, @actualizacion);
            """;
        insert.Parameters.AddWithValue("@id", nuevoId);
        insert.Parameters.AddWithValue("@titulo", titulo);
        insert.Parameters.AddWithValue("@creacion", ahora);
        insert.Parameters.AddWithValue("@actualizacion", ahora);
        insert.ExecuteNonQuery();

        return nuevoId;
    }

    public void GuardarMensaje(
        string conversacionId,
        string rol,
        string contenido,
        string? motorUsado,
        IReadOnlyList<FuenteArticuloDto> fuentes)
    {
        using SqliteConnection conn = AbrirConexion();
        string ahora = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture);
        string fuentesJson = JsonSerializer.Serialize(fuentes, JsonOptions);

        using SqliteTransaction tx = conn.BeginTransaction();

        using (SqliteCommand insert = conn.CreateCommand())
        {
            insert.Transaction = tx;
            insert.CommandText = """
                INSERT INTO Mensajes (ConversacionId, Rol, Contenido, MotorUsado, FuentesJson, FechaUtc)
                VALUES (@cid, @rol, @contenido, @motor, @fuentes, @fecha);
                """;
            insert.Parameters.AddWithValue("@cid", conversacionId);
            insert.Parameters.AddWithValue("@rol", rol);
            insert.Parameters.AddWithValue("@contenido", contenido);
            insert.Parameters.AddWithValue("@motor", (object?)motorUsado ?? DBNull.Value);
            insert.Parameters.AddWithValue("@fuentes", fuentesJson);
            insert.Parameters.AddWithValue("@fecha", ahora);
            insert.ExecuteNonQuery();
        }

        using (SqliteCommand update = conn.CreateCommand())
        {
            update.Transaction = tx;
            update.CommandText = """
                UPDATE Conversaciones
                SET FechaActualizacionUtc = @fecha
                WHERE Id = @cid;
                """;
            update.Parameters.AddWithValue("@fecha", ahora);
            update.Parameters.AddWithValue("@cid", conversacionId);
            update.ExecuteNonQuery();
        }

        tx.Commit();
    }

    public IReadOnlyList<ConversacionResumenDto> ListarConversaciones(int limite = 30)
    {
        using SqliteConnection conn = AbrirConexion();
        using SqliteCommand cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT c.Id, c.Titulo, c.FechaCreacionUtc, c.FechaActualizacionUtc,
                   COUNT(m.Id) AS TotalMensajes
            FROM Conversaciones c
            LEFT JOIN Mensajes m ON m.ConversacionId = c.Id
            GROUP BY c.Id, c.Titulo, c.FechaCreacionUtc, c.FechaActualizacionUtc
            ORDER BY c.FechaActualizacionUtc DESC
            LIMIT @limite;
            """;
        cmd.Parameters.AddWithValue("@limite", limite);

        List<ConversacionResumenDto> list = [];
        using SqliteDataReader reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            list.Add(new ConversacionResumenDto(
                reader.GetString(0),
                reader.GetString(1),
                DateTime.Parse(reader.GetString(2), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
                DateTime.Parse(reader.GetString(3), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
                reader.GetInt32(4)));
        }

        return list;
    }

    public ConversacionDetalleDto? ObtenerConversacion(string conversacionId)
    {
        using SqliteConnection conn = AbrirConexion();

        string? titulo = null;
        DateTime creacion = default;
        DateTime actualizacion = default;

        using (SqliteCommand headCmd = conn.CreateCommand())
        {
            headCmd.CommandText = """
                SELECT Titulo, FechaCreacionUtc, FechaActualizacionUtc
                FROM Conversaciones
                WHERE Id = @id;
                """;
            headCmd.Parameters.AddWithValue("@id", conversacionId);
            using SqliteDataReader r = headCmd.ExecuteReader();
            if (!r.Read())
            {
                return null;
            }

            titulo = r.GetString(0);
            creacion = DateTime.Parse(r.GetString(1), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
            actualizacion = DateTime.Parse(r.GetString(2), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
        }

        List<MensajeDto> mensajes = [];
        using (SqliteCommand msgCmd = conn.CreateCommand())
        {
            msgCmd.CommandText = """
                SELECT Id, Rol, Contenido, MotorUsado, FuentesJson, FechaUtc
                FROM Mensajes
                WHERE ConversacionId = @id
                ORDER BY Id ASC;
                """;
            msgCmd.Parameters.AddWithValue("@id", conversacionId);

            using SqliteDataReader mr = msgCmd.ExecuteReader();
            while (mr.Read())
            {
                string fuentesRaw = mr.GetString(4);
                List<FuenteArticuloDto> fuentes = JsonSerializer.Deserialize<List<FuenteArticuloDto>>(fuentesRaw, JsonOptions) ?? [];

                mensajes.Add(new MensajeDto(
                    mr.GetInt64(0),
                    mr.GetString(1),
                    mr.GetString(2),
                    mr.IsDBNull(3) ? null : mr.GetString(3),
                    fuentes,
                    DateTime.Parse(mr.GetString(5), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind)));
            }
        }

        return new ConversacionDetalleDto(conversacionId, titulo, creacion, actualizacion, mensajes);
    }

    public bool EliminarConversacion(string conversacionId)
    {
        using SqliteConnection conn = AbrirConexion();
        using SqliteCommand cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM Conversaciones WHERE Id = @id;";
        cmd.Parameters.AddWithValue("@id", conversacionId);
        return cmd.ExecuteNonQuery() > 0;
    }

    private static string GenerarTitulo(string pregunta)
    {
        string limpia = pregunta.Trim().Replace("\r", " ").Replace("\n", " ");
        return limpia.Length <= 64 ? limpia : $"{limpia[..61].TrimEnd()}...";
    }
}
