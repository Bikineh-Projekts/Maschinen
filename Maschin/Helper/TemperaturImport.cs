using System.Globalization;
using System.IO.Compression;
using MaschinenDataein.Models;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;

namespace MaschinenDataein.Helper
{
    /// <summary>
    /// Einmaliger Import der Temperaturdaten aus der Masterarbeit (Nov 2024 – Mai 2025).
    /// Quelle: Daten/Temperaturdaten_10s.csv.gz – Originaldaten (1 s) auf einen Wert je Maschine und 10 s ausgedünnt.
    ///
    /// Läuft kurz nach dem Start im Hintergrund und nur, wenn die Tabelle noch weniger als 100.000 Zeilen hat.
    /// Zeilen, die zeitlich in bereits vorhandene Daten einer Maschine fallen, werden übersprungen (keine Doppelten).
    /// Rückgängig machen (SQL): DELETE FROM "Temperaturdaten" WHERE "Id" > (Id-Grenze im Log).
    /// </summary>
    public class TemperaturImport : BackgroundService
    {
        private const int Schwelle = 100_000;
        /// <summary>Letzter Stand des Imports – abrufbar unter /Home/ImportStatus (ohne Zugangsdaten).</summary>
        public static string Status { get; private set; } = "noch nicht gestartet";
        private readonly IServiceProvider _dienste;
        private readonly ILogger<TemperaturImport> _logger;
        private readonly IWebHostEnvironment _umgebung;

        public TemperaturImport(IServiceProvider dienste, ILogger<TemperaturImport> logger, IWebHostEnvironment umgebung)
        {
            _dienste = dienste;
            _logger = logger;
            _umgebung = umgebung;
        }

        protected override async Task ExecuteAsync(CancellationToken ct)
        {
            var datei = Path.Combine(_umgebung.ContentRootPath, "Daten", "Temperaturdaten_10s.csv.gz");
            if (!File.Exists(datei)) { Status = "Datei fehlt: " + datei; return; }
            Status = "wartet auf Start";

            try
            {
                await Task.Delay(TimeSpan.FromSeconds(20), ct);   // Start der Anwendung nicht verzögern

                using var scope = _dienste.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<MaschinenDbContext>();

                var anzahl = await db.Temperaturdaten.LongCountAsync(ct);
                if (anzahl >= Schwelle)
                {
                    Status = $"übersprungen: Tabelle hat bereits {anzahl} Zeilen";
                    _logger.LogInformation("Temperatur-Import übersprungen: Tabelle hat bereits {Anzahl} Zeilen.", anzahl);
                    return;
                }

                // Bereits vorhandene Zeitbereiche je Maschine – dort nichts doppelt einfügen
                var bereiche = await db.Temperaturdaten.AsNoTracking()
                    .GroupBy(x => x.MaschinenId)
                    .Select(g => new { MaschinenId = g.Key, Von = g.Min(x => x.Timestamp), Bis = g.Max(x => x.Timestamp) })
                    .ToDictionaryAsync(x => x.MaschinenId, x => (x.Von, x.Bis), ct);
                var maxId = await db.Temperaturdaten.MaxAsync(x => (long?)x.Id, ct) ?? 0;

                var verbindung = (NpgsqlConnection)db.Database.GetDbConnection();
                if (verbindung.State != System.Data.ConnectionState.Open) await verbindung.OpenAsync(ct);

                long eingefuegt = 0;
                Status = $"läuft (vorher {anzahl} Zeilen, max Id {maxId})";
                await using (var schreiber = await verbindung.BeginBinaryImportAsync(
                    "COPY \"Temperaturdaten\" (\"Id\", \"Timestamp\", \"MaschinenId\", \"PRnummer\", \"Solltemp1\", \"Isstemp1\", \"Solltemp2\", \"Isstemp2\") FROM STDIN (FORMAT BINARY)", ct))
                {
                    await using var datenstrom = File.OpenRead(datei);
                    await using var entpackt = new GZipStream(datenstrom, CompressionMode.Decompress);
                    using var leser = new StreamReader(entpackt);

                    await leser.ReadLineAsync(ct);   // Kopfzeile
                    string? zeile;
                    while ((zeile = await leser.ReadLineAsync(ct)) != null)
                    {
                        var t = zeile.Split(';');
                        if (t.Length < 7) continue;
                        var zeit = DateTime.ParseExact(t[0], "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
                        var maschine = long.Parse(t[1], CultureInfo.InvariantCulture);
                        if (bereiche.TryGetValue(maschine, out var b) && zeit >= b.Von && zeit <= b.Bis) continue;

                        await schreiber.StartRowAsync(ct);
                        await schreiber.WriteAsync(maxId + eingefuegt + 1, NpgsqlDbType.Bigint, ct);   // Spalte Id hat in der Datenbank keinen Standardwert
                        await schreiber.WriteAsync(zeit, NpgsqlDbType.Timestamp, ct);
                        await schreiber.WriteAsync(maschine, NpgsqlDbType.Bigint, ct);
                        for (int i = 2; i <= 6; i++)
                            await schreiber.WriteAsync(int.Parse(t[i], CultureInfo.InvariantCulture), NpgsqlDbType.Integer, ct);
                        eingefuegt++;
                    }
                    await schreiber.CompleteAsync(ct);
                }

                // Falls doch eine Sequenz an Id hängt: auf den neuen Höchstwert setzen
                try
                {
                    await using var befehl = new NpgsqlCommand(
                        "SELECT setval(pg_get_serial_sequence('\"Temperaturdaten\"', 'Id'), (SELECT MAX(\"Id\") FROM \"Temperaturdaten\"))", verbindung);
                    await befehl.ExecuteScalarAsync(ct);
                }
                catch (Exception ex) { _logger.LogInformation("Keine Sequenz an Temperaturdaten.Id: {Meldung}", ex.Message); }

                Status = $"fertig: {eingefuegt} Zeilen eingefügt, neue Ids > {maxId} ({DateTime.Now:dd.MM.yyyy HH:mm})";
                _logger.LogInformation("Temperatur-Import fertig: {Anzahl} Zeilen eingefügt (neue Ids > {MaxId}).", eingefuegt, maxId);
            }
            catch (OperationCanceledException)
            {
                Status = "abgebrochen (Anwendung beendet)";
                // Anwendung wird beendet – Import beim nächsten Start erneut (COPY ist atomar)
            }
            catch (Exception ex)
            {
                Status = "Fehler: " + ex.GetType().Name + ": " + ex.Message + (ex.InnerException != null ? " | " + ex.InnerException.Message : "");
                _logger.LogError(ex, "Temperatur-Import fehlgeschlagen.");
            }
        }
    }
}
