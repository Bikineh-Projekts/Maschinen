using MaschinenDataein.Models;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace MaschinenDataein.Helper
{
    /// <summary>
    /// Legt beim Start fehlende Tabellen, Spalten, Indizes und Beispiel-Stammdaten an (Datenbank/Schema.sql).
    /// Damit genügt für eine neue Datenbank ein Connection String – alles andere richtet die Anwendung selbst ein.
    /// Vorhandene Daten bleiben unverändert.
    /// </summary>
    public static class DatenbankSchema
    {
        public static async Task AktualisierenAsync(MaschinenDbContext db, string contentRoot, ILogger logger)
        {
            var datei = Path.Combine(contentRoot, "Datenbank", "Schema.sql");
            if (!File.Exists(datei))
            {
                logger.LogWarning("Schema-Datei fehlt: {Datei}", datei);
                return;
            }

            var verbindung = (NpgsqlConnection)db.Database.GetDbConnection();
            await verbindung.OpenAsync();
            try
            {
                await using var befehl = new NpgsqlCommand(await File.ReadAllTextAsync(datei), verbindung);
                await befehl.ExecuteNonQueryAsync();
                logger.LogInformation("Datenbankschema geprüft ({Datei})", Path.GetFileName(datei));
            }
            finally
            {
                await verbindung.CloseAsync();
            }
        }
    }
}
