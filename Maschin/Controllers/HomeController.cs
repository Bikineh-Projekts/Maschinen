using System.Diagnostics;
using MaschinenDataein.Models;
using MaschinenDataein.Models.Data;
using MaschinenDataein.Models.ModelView;
using MaschinenDataein.Helper;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MaschinenDataein.Controllers
{
    public class HomeController : Controller
    {
        private readonly MaschinenDbContext _context;
        private readonly ILogger<HomeController> _logger;

        public HomeController(MaschinenDbContext context, ILogger<HomeController> logger)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        [HttpGet]
        /// <summary>Stand des einmaligen Temperatur-Imports (Masterarbeit-Daten).</summary>
        public IActionResult ImportStatus() => Content(MaschinenDataein.Helper.TemperaturImport.Status);

        public async Task<IActionResult> Index(CancellationToken ct)
        {
            var model = new DashboardModelView();

            try
            {
                // Die Startseite soll genau die zwei zuletzt aktiven Maschinen zeigen.
                // So erscheinen leere Demo-Stammdatensätze nicht als zusätzliche Maschine.
                var maschinen = DropDownListHelper.GetAktiveMaschinen(_context);
                var maschinenIds = maschinen.Select(m => m.Id).ToList();

                foreach (var maschine in maschinen)
                    model.Kacheln.Add(await BaueKachelAsync(maschine, ct));

                model.Ereignisse = await LadeEreignisseAsync(maschinenIds, ct);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Fehler beim Laden der Startseite");
                ViewBag.Fehler = "Die Daten konnten nicht geladen werden. Bitte später erneut versuchen.";
            }

            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> Index(string? dummy, CancellationToken ct) => Index(ct);

        // ─────────────────────────────────────────────────────────────────────
        // Kachel einer Maschine: jeweils der neueste Datensatz je Tabelle
        // ─────────────────────────────────────────────────────────────────────
        private async Task<MaschinenKachel> BaueKachelAsync(Maschine maschine, CancellationToken ct)
        {
            var id = maschine.Id;
            var kachel = new MaschinenKachel { MaschinenId = id, Bezeichnung = maschine.Bezeichnung };

            var leistung = await _context.Leistungsdaten.AsNoTracking()
                .Where(x => x.MaschinenId == id).OrderByDescending(x => x.Timestamp).FirstOrDefaultAsync(ct);
            var alarm = await _context.Alarmdaten.AsNoTracking()
                .Where(x => x.MaschinenId == id).OrderByDescending(x => x.Timestamp).FirstOrDefaultAsync(ct);
            var zustand = await _context.Zustandsdaten.AsNoTracking().Include(x => x.Zustandsmeldung)
                .Where(x => x.MaschinenId == id).OrderByDescending(x => x.Timestamp).FirstOrDefaultAsync(ct);
            var stoerung = await _context.Stoerungsdaten.AsNoTracking().Include(x => x.Stoerungsmeldung)
                .Where(x => x.MaschinenId == id).OrderByDescending(x => x.Timestamp).FirstOrDefaultAsync(ct);
            var temperatur = await _context.Temperaturdaten.AsNoTracking()
                .Where(x => x.MaschinenId == id).OrderByDescending(x => x.Timestamp).FirstOrDefaultAsync(ct);

            // Produktion am Tag des neuesten Leistungsdatensatzes
            if (leistung != null)
            {
                kachel.Programm = LeerZuNull(ProgrammnamenHelper.GetName(id, leistung.PRnummer)) ?? $"Programm {leistung.PRnummer}";

                var tag = leistung.Timestamp.Date;
                var folgetag = tag.AddDays(1);
                kachel.ProduktionsTag = tag;

                var tagesWerte = await _context.Leistungsdaten.AsNoTracking()
                    .Where(x => x.MaschinenId == id && x.Timestamp >= tag && x.Timestamp < folgetag)
                    .OrderBy(x => x.Timestamp).ThenBy(x => x.Id)
                    .Select(x => new { x.Timestamp, x.Packungszaeler, x.Maschinentakte })
                    .ToListAsync(ct);

                // Packungszaeler und Maschinentakte sind Zählerstände, keine Ereigniswerte.
                // Sie dürfen daher nicht über sämtliche Mess-Snapshots aufsummiert werden.
                // Der letzte Stand vor Tagesbeginn hilft, Tagesgrenzen und Zähler-Resets korrekt
                // zu behandeln. Bei einem Reset wird der neue Zählerstand als Delta gezählt.
                var letzterStandVorTag = await _context.Leistungsdaten.AsNoTracking()
                    .Where(x => x.MaschinenId == id && x.Timestamp < tag)
                    .OrderByDescending(x => x.Timestamp).ThenByDescending(x => x.Id)
                    .Select(x => new { x.Packungszaeler, x.Maschinentakte })
                    .FirstOrDefaultAsync(ct);

                int? vorherPackungen = letzterStandVorTag?.Packungszaeler;
                int? vorherTakte = letzterStandVorTag?.Maschinentakte;

                foreach (var w in tagesWerte)
                {
                    var deltaPackungen = ZaehlerDelta(vorherPackungen, w.Packungszaeler);
                    var deltaTakte = ZaehlerDelta(vorherTakte, w.Maschinentakte);

                    kachel.Packungen += deltaPackungen;
                    kachel.Takte += deltaTakte;
                    kachel.TakteProStunde[w.Timestamp.Hour] += deltaTakte;

                    vorherPackungen = w.Packungszaeler;
                    vorherTakte = w.Maschinentakte;
                }

                var soll = await _context.Planung.AsNoTracking()
                    .Where(p => p.MaschinenId == id && p.Datum >= tag && p.Datum < folgetag)
                    .SumAsync(p => (int?)p.Sollmenge, ct);
                kachel.SollMenge = soll is > 0 ? soll : null;

                // Vergleichswert für die Packungen-Messuhr: Median der Tagesmengen der letzten 30 Tage vor dem Produktionstag
                // (Tagesmenge = höchster minus niedrigster Zählerstand des Tages; Tage ohne Produktion zählen nicht)
                var tagesMengen = await _context.Leistungsdaten.AsNoTracking()
                    .Where(x => x.MaschinenId == id && x.Timestamp >= tag.AddDays(-30) && x.Timestamp < tag)
                    .GroupBy(x => x.Timestamp.Date)
                    .Select(g => g.Max(x => x.Packungszaeler) - g.Min(x => x.Packungszaeler))
                    .ToListAsync(ct);
                var positiv = tagesMengen.Where(m => m > 0).OrderBy(m => m).ToList();
                if (positiv.Count >= 3)
                    kachel.UeblichePackungen = positiv[positiv.Count / 2];
            }

            if (alarm != null)
            {
                kachel.AktiveAlarme = alarm.AktiveAlarmNummern()
                    .Select(n => AlarmnamenHelper.Alarmnamen.TryGetValue(n, out var name) ? name.TrimEnd('!') : $"Alarm {n}")
                    .Distinct()
                    .ToList();
            }

            if (zustand != null)
            {
                kachel.Zustand = zustand.Zustandsmeldung?.Meldung;
                kachel.ZustandSeit = zustand.Timestamp;
            }

            // Code 0 der Steuerung heißt "keine" – das ist keine Störung und wird nicht angezeigt
            var echteStoerung = stoerung != null && !IstKeineStoerung(stoerung.Stoerungsmeldung?.Meldung);
            if (echteStoerung)
            {
                kachel.LetzteStoerung = LeerZuNull(stoerung!.Stoerungsmeldung?.Meldung) ?? "Störung";
                kachel.LetzteStoerungZeit = stoerung.Timestamp;
            }

            if (temperatur != null)
            {
                // REGEL (siehe SiteHelper): NUR Isstemp2 ÷ 10, alle anderen unverändert
                // Ungültige Rohwerte (Fühler liefert nicht = 10000) werden nicht angezeigt
                kachel.Soll1 = SiteHelper.SollGueltig(temperatur.Solltemp1) ? SiteHelper.Temperatur(temperatur.Solltemp1) : null;
                kachel.Ist1 = SiteHelper.IstGueltig(temperatur.Isstemp1) ? SiteHelper.Temperatur(temperatur.Isstemp1) : null;
                kachel.Soll2 = SiteHelper.SollGueltig(temperatur.Solltemp2) ? SiteHelper.Temperatur(temperatur.Solltemp2) : null;
                kachel.Ist2 = SiteHelper.IstGueltig(temperatur.Isstemp2) ? SiteHelper.Isstemp2(temperatur.Isstemp2) : null;      // ÷ 10
            }

            kachel.Stand = new DateTime?[] { leistung?.Timestamp, alarm?.Timestamp, zustand?.Timestamp, stoerung?.Timestamp, temperatur?.Timestamp }
                .Where(t => t.HasValue).Max();

            kachel.Veraltet = kachel.Stand.HasValue && kachel.Stand.Value < DateTime.Now.AddMinutes(-MaschinenKachel.VeraltetNachMinuten);

            BestimmeStatus(kachel, alarm, echteStoerung ? stoerung : null);
            return kachel;
        }

        /// <summary>
        /// Differenz zweier SPS-Zählerstände. Wenn der neue Wert kleiner ist, wurde
        /// der Zähler vermutlich zurückgesetzt; der neue Stand ist dann die Menge seit Reset.
        /// Wenn es keinen Vorwert gibt, kann nur der aktuelle Stand als Näherung dienen.
        /// </summary>
        private static long ZaehlerDelta(int? vorher, int aktuell)
        {
            var neu = Math.Max(0, aktuell);
            if (!vorher.HasValue) return neu;

            var alt = Math.Max(0, vorher.Value);
            return neu >= alt ? (long)neu - alt : neu;
        }

        /// <summary>
        /// Status aus dem letzten bekannten Stand:
        /// aktiver Alarm im neuesten Alarmdatensatz → kritisch,
        /// Störung kurz vor dem letzten Stand → Warnung, sonst gut (mit Zustandstext).
        /// </summary>
        private static void BestimmeStatus(MaschinenKachel k, Alarmdaten? alarm, StoerungsDaten? stoerung)
        {
            if (k.Stand is null)
            {
                k.Status = KachelStatus.Unbekannt;
                k.StatusText = "Keine Daten";
                return;
            }

            var stand = k.Stand.Value;

            if (k.AktiveAlarme.Count > 0 && alarm != null && alarm.Timestamp >= stand.AddMinutes(-15))
            {
                k.Status = KachelStatus.Kritisch;
                k.StatusText = k.AktiveAlarme.Count == 1 ? "Alarm" : $"{k.AktiveAlarme.Count} Alarme";
                return;
            }

            if (stoerung != null && stoerung.Timestamp >= stand.AddMinutes(-15))
            {
                k.Status = KachelStatus.Warnung;
                k.StatusText = "Störung";
                return;
            }

            // Zustandsmeldungen mit "!" sind Aufforderungen an den Bediener (z. B. "Bitte Reset-Taste betätigen!")
            var zustand = LeerZuNull(k.Zustand);
            if (zustand != null && zustand.EndsWith('!'))
            {
                k.Status = KachelStatus.Warnung;
                k.StatusText = zustand;
                return;
            }

            if (k.Stufe1 == KachelStatus.Kritisch || k.Stufe2 == KachelStatus.Kritisch ||
                k.Stufe1 == KachelStatus.Warnung || k.Stufe2 == KachelStatus.Warnung)
            {
                k.Status = KachelStatus.Warnung;
                k.StatusText = "Temperaturabweichung";
                return;
            }

            k.Status = KachelStatus.Gut;
            k.StatusText = zustand ?? "In Betrieb";
        }

        /// <summary>Störungsmeldung "keine" (Code 0) bedeutet: es liegt keine Störung vor.</summary>
        private static bool IstKeineStoerung(string? meldung)
        {
            var text = LeerZuNull(meldung);
            return text is null
                || text.Equals("keine", StringComparison.OrdinalIgnoreCase)
                || text.Equals("keine Störung", StringComparison.OrdinalIgnoreCase)
                || text == "0";
        }

        // ─────────────────────────────────────────────────────────────────────
        // Ereignisverlauf: Alarme, Störungen und Zustandswechsel zusammen
        // ─────────────────────────────────────────────────────────────────────
        private async Task<List<Ereignis>> LadeEreignisseAsync(List<long> maschinenIds, CancellationToken ct)
        {
            const int anzahl = 15;
            if (maschinenIds.Count == 0) return new List<Ereignis>();

            var alarme = await _context.Alarmdaten.AsNoTracking().Include(a => a.Maschine)
                .Where(a => maschinenIds.Contains(a.MaschinenId))
                .Where(Alarmdaten.HatAktivenAlarm)
                .OrderByDescending(a => a.Timestamp).Take(anzahl).ToListAsync(ct);

            var stoerungen = await _context.Stoerungsdaten.AsNoTracking()
                .Include(s => s.Maschine).Include(s => s.Stoerungsmeldung)
                .Where(s => maschinenIds.Contains(s.MaschinenId))
                .OrderByDescending(s => s.Timestamp).Take(anzahl).ToListAsync(ct);

            var zustaende = await _context.Zustandsdaten.AsNoTracking()
                .Include(z => z.Maschine).Include(z => z.Zustandsmeldung)
                .Where(z => maschinenIds.Contains(z.MaschinenId))
                .OrderByDescending(z => z.Timestamp).Take(anzahl).ToListAsync(ct);

            var liste = new List<Ereignis>();

            liste.AddRange(alarme.Select(a => new Ereignis
            {
                Zeit = a.Timestamp,
                Maschine = a.Maschine?.Bezeichnung ?? $"Maschine {a.MaschinenId}",
                Art = "Alarm",
                Stufe = KachelStatus.Kritisch,
                Text = string.Join(" · ", a.AktiveAlarmNummern()
                    .Select(n => AlarmnamenHelper.Alarmnamen.TryGetValue(n, out var name) ? name.TrimEnd('!') : $"Alarm {n}")
                    .Distinct())
            }));

            liste.AddRange(stoerungen.Where(s => !IstKeineStoerung(s.Stoerungsmeldung?.Meldung)).Select(s => new Ereignis
            {
                Zeit = s.Timestamp,
                Maschine = s.Maschine?.Bezeichnung ?? $"Maschine {s.MaschinenId}",
                Art = "Störung",
                Stufe = KachelStatus.Warnung,
                Text = s.Stoerungsmeldung?.Meldung ?? "Störung"
            }));

            liste.AddRange(zustaende.Select(z => new Ereignis
            {
                Zeit = z.Timestamp,
                Maschine = z.Maschine?.Bezeichnung ?? $"Maschine {z.MaschinenId}",
                Art = "Zustand",
                Stufe = KachelStatus.Gut,
                Text = z.Zustandsmeldung?.Meldung ?? "Zustandswechsel"
            }));

            return liste.OrderByDescending(e => e.Zeit).Take(anzahl).ToList();
        }

        private static string? LeerZuNull(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

        public IActionResult Privacy()
        {
            return View();
        }

        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public IActionResult Error()
        {
            return View(new ErrorViewModel
            {
                RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier
            });
        }
    }
}
