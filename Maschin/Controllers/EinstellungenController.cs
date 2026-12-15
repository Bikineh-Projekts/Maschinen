using System.Net;
using System.Security.Cryptography;
using System.Text;
using MaschinenDataein.Helper;
using MaschinenDataein.Models;
using MaschinenDataein.Models.Data;
using MaschinenDataein.Models.ModelView;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MaschinenDataein.Controllers
{
    /// <summary>
    /// Stammdaten pflegen: Maschinen (Id, Bezeichnung, IP-Adresse, aktiv) und ihre Programme (Nummer → Name, Solltemperaturen).
    /// Ändern nur mit dem Passwort aus der Konfiguration „Verwaltung:Passwort“ (Umgebungsvariable Verwaltung__Passwort).
    /// Ohne konfiguriertes Passwort ist die Seite nur lesbar.
    /// </summary>
    public class EinstellungenController : Controller
    {
        private const string SitzungSchluessel = "EinstellungenFreigeschaltet";
        private readonly MaschinenDbContext _context;
        private readonly IConfiguration _konfiguration;

        public EinstellungenController(MaschinenDbContext context, IConfiguration konfiguration)
        {
            _context = context;
            _konfiguration = konfiguration;
        }

        private string Passwort => _konfiguration["Verwaltung:Passwort"] ?? "";
        private bool Freigeschaltet => Passwort.Length > 0 && HttpContext.Session.GetString(SitzungSchluessel) == "ja";

        public async Task<IActionResult> Index(long? bearbeiten, long? maschine, int? programm, CancellationToken ct)
        {
            var maschinen = await _context.Maschinen.AsNoTracking().OrderBy(m => m.Id).ToListAsync(ct);
            var letzte = await _context.Leistungsdaten.AsNoTracking()
                .GroupBy(x => x.MaschinenId).Select(g => new { g.Key, Zeit = g.Max(x => x.Timestamp) })
                .ToDictionaryAsync(x => x.Key, x => x.Zeit, ct);
            var letzteTemp = await _context.Temperaturdaten.AsNoTracking()
                .GroupBy(x => x.MaschinenId).Select(g => new { g.Key, Zeit = g.Max(x => x.Timestamp) })
                .ToDictionaryAsync(x => x.Key, x => x.Zeit, ct);
            var anzahl = await _context.Programme.AsNoTracking()
                .GroupBy(p => p.MaschinenId).Select(g => new { g.Key, Anzahl = g.Count() })
                .ToDictionaryAsync(x => x.Key, x => x.Anzahl, ct);

            var model = new EinstellungenModelView
            {
                Freigeschaltet = Freigeschaltet,
                PasswortKonfiguriert = Passwort.Length > 0,
                Maschinen = maschinen.Select(m => new MaschinenZeile
                {
                    Maschine = m,
                    LetzteDaten = new[] { letzte.GetValueOrDefault(m.Id), letzteTemp.GetValueOrDefault(m.Id) }.Max() is DateTime d && d > DateTime.MinValue ? d : null,
                    Programme = anzahl.GetValueOrDefault(m.Id)
                }).ToList()
            };

            if (bearbeiten is long id && maschinen.FirstOrDefault(m => m.Id == id) is { } vorhandene)
            {
                model.Formular = vorhandene;
                model.FormularNeu = false;
            }
            else
            {
                model.Formular = new Maschine { Id = maschinen.Count > 0 ? maschinen.Max(m => m.Id) + 1 : 1, Aktiv = true };
            }

            model.ProgrammMaschine = maschine ?? maschinen.FirstOrDefault(m => m.Aktiv)?.Id ?? maschinen.FirstOrDefault()?.Id ?? 0;
            model.Programme = await _context.Programme.AsNoTracking()
                .Where(p => p.MaschinenId == model.ProgrammMaschine)
                .OrderBy(p => p.PRnummer).ToListAsync(ct);
            if (programm is int pr && model.Programme.FirstOrDefault(p => p.PRnummer == pr) is { } p)
            {
                model.ProgrammFormular = p;
                model.ProgrammNeu = false;
            }
            else
            {
                model.ProgrammFormular = new Programm { MaschinenId = model.ProgrammMaschine };
            }

            ViewBag.Meldung = TempData["Meldung"];
            ViewBag.Fehler = TempData["Fehler"];
            return View(model);
        }

        [HttpPost, ValidateAntiForgeryToken]
        public IActionResult Anmelden(string? passwort)
        {
            if (Passwort.Length > 0 && passwort != null &&
                CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(passwort), Encoding.UTF8.GetBytes(Passwort)))
            {
                HttpContext.Session.SetString(SitzungSchluessel, "ja");
                TempData["Meldung"] = "Bearbeiten freigeschaltet.";
            }
            else
            {
                TempData["Fehler"] = "Passwort falsch.";
            }
            return RedirectToAction(nameof(Index));
        }

        [HttpPost, ValidateAntiForgeryToken]
        public IActionResult Abmelden()
        {
            HttpContext.Session.Remove(SitzungSchluessel);
            return RedirectToAction(nameof(Index));
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> MaschineSpeichern(long id, string? bezeichnung, string? ipAdresse, bool aktiv, bool neu, CancellationToken ct)
        {
            if (!Freigeschaltet) return Gesperrt();

            bezeichnung = bezeichnung?.Trim();
            ipAdresse = string.IsNullOrWhiteSpace(ipAdresse) ? null : ipAdresse.Trim();
            if (id <= 0 || string.IsNullOrWhiteSpace(bezeichnung))
                return Fehler("Bitte eine Maschinen-Id größer 0 und eine Bezeichnung angeben.", bearbeiten: neu ? null : id);
            if (ipAdresse != null && !IPAddress.TryParse(ipAdresse, out _) && Uri.CheckHostName(ipAdresse) == UriHostNameType.Unknown)
                return Fehler($"„{ipAdresse}“ ist keine gültige IP-Adresse.", bearbeiten: neu ? null : id);

            var maschine = await _context.Maschinen.FindAsync(new object[] { id }, ct);
            if (neu)
            {
                if (maschine != null) return Fehler($"Die Id {id} ist schon vergeben ({maschine.Bezeichnung}).");
                _context.Maschinen.Add(new Maschine { Id = id, Bezeichnung = bezeichnung!, IpAdresse = ipAdresse, Aktiv = aktiv });
            }
            else
            {
                if (maschine == null) return Fehler($"Maschine {id} nicht gefunden.");
                maschine.Bezeichnung = bezeichnung!;
                maschine.IpAdresse = ipAdresse;
                maschine.Aktiv = aktiv;
            }
            await _context.SaveChangesAsync(ct);
            TempData["Meldung"] = $"Maschine „{bezeichnung}“ gespeichert.";
            return RedirectToAction(nameof(Index), new { maschine = id });
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> ProgrammSpeichern(long maschinenId, int prnummer, string? name, decimal? sollForm, decimal? sollSiegel, bool neu, CancellationToken ct)
        {
            if (!Freigeschaltet) return Gesperrt();

            name = name?.Trim();
            if (prnummer < 0 || string.IsNullOrWhiteSpace(name))
                return Fehler("Bitte Programmnummer (ab 0) und Namen angeben.", maschine: maschinenId);
            if (sollForm is < 20 or > 260 || sollSiegel is < 20 or > 260)
                return Fehler("Solltemperaturen bitte in °C zwischen 20 und 260 angeben (oder leer lassen).", maschine: maschinenId);
            if (!await _context.Maschinen.AnyAsync(m => m.Id == maschinenId, ct))
                return Fehler($"Maschine {maschinenId} nicht gefunden.");

            var programm = await _context.Programme.FindAsync(new object[] { maschinenId, prnummer }, ct);
            if (neu && programm != null)
                return Fehler($"Programm {prnummer} gibt es auf dieser Maschine schon ({programm.Name}).", maschine: maschinenId);
            if (programm == null)
            {
                programm = new Programm { MaschinenId = maschinenId, PRnummer = prnummer };
                _context.Programme.Add(programm);
            }
            programm.Name = name!;
            programm.SollForm = sollForm;
            programm.SollSiegel = sollSiegel;
            await _context.SaveChangesAsync(ct);

            ProgrammnamenHelper.Laden(_context);
            TempData["Meldung"] = $"Programm {prnummer} „{name}“ gespeichert.";
            return RedirectToAction(nameof(Index), new { maschine = maschinenId });
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> ProgrammLoeschen(long maschinenId, int prnummer, CancellationToken ct)
        {
            if (!Freigeschaltet) return Gesperrt();

            var programm = await _context.Programme.FindAsync(new object[] { maschinenId, prnummer }, ct);
            if (programm != null)
            {
                _context.Programme.Remove(programm);
                await _context.SaveChangesAsync(ct);
                ProgrammnamenHelper.Laden(_context);
                TempData["Meldung"] = $"Programm {prnummer} gelöscht.";
            }
            return RedirectToAction(nameof(Index), new { maschine = maschinenId });
        }

        private IActionResult Gesperrt()
        {
            TempData["Fehler"] = "Zum Ändern bitte zuerst mit dem Verwaltungs-Passwort freischalten.";
            return RedirectToAction(nameof(Index));
        }

        private IActionResult Fehler(string meldung, long? bearbeiten = null, long? maschine = null)
        {
            TempData["Fehler"] = meldung;
            return RedirectToAction(nameof(Index), new { bearbeiten, maschine });
        }
    }
}
