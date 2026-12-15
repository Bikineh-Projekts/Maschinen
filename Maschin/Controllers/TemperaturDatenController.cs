using System;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MaschinenDataein.Controllers.Model;
using MaschinenDataein.Helper;
using MaschinenDataein.Models;
using MaschinenDataein.Models.ModelView;
using MaschinenDataein.Models.PaginatedModel;
using X.PagedList;


namespace MaschinenDataein.Controllers
{
    public class TemperaturDatenController : ControllerModel
    {
        public TemperaturDatenController(MaschinenDbContext context)
            : base(context, "TemperaturDaten")
        {
        }

        public IActionResult Index()
        {
            _actionName = "Data";
            FilterModelView model = GetFilterModelViewCookie();
            SetViewBagFilter(model, "Data", "TemperaturDaten");
            ViewData["IsShowId"] = true;
            return View();
        }

        public IActionResult Data(int pageNumber)
        {
            _actionName = "Data";
            FilterModelView model = GetFilterModelViewCookie();
            SetViewBagFilter(model, "Index", "TemperaturDaten");

            var aktiveMaschinenIds = DropDownListHelper.GetAktiveMaschinen(_context).Select(m => m.Id).ToList();

            var query = _context.Temperaturdaten
                .Include(x => x.Maschine)
                .ImZeitraum(model.DatumVon, model.DatumBis)
                .FuerAktiveMaschinen(model.MaschinenId, aktiveMaschinenIds)
                .NeuesteZuerst();

            if (pageNumber <= 0)
                pageNumber = 1;

            // Nur die aktuelle Seite aus der Datenbank laden
            var pagedList = query.ToPagedList(pageNumber, 50);

            List<TemperaturdatenModelView> modelView = pagedList
                .Select(x => new TemperaturdatenModelView
                {
                    Id          = x.Id,
                    MaschinenId = x.MaschinenId,
                    Maschine    = x.Maschine?.Bezeichnung,
                    Timestamp   = x.Timestamp,
                    Name        = ProgrammnamenHelper.GetName(x.MaschinenId, x.PRnummer),
                    Solltemp1   = x.Solltemp1,
                    Isstemp1    = x.Isstemp1,
                    Solltemp2   = x.Solltemp2,
                    Isstemp2    = x.Isstemp2
                })
                .ToList();

            PaginatedListItem paginatedListItem = new(
                pagedList.PageNumber,
                pagedList.PageCount,
                pagedList.IsFirstPage,
                pagedList.IsLastPage,
                "Data"
            )
            {
                TotalItemCount  = pagedList.TotalItemCount,
                FirstItemOnPage = pagedList.FirstItemOnPage,
                LastItemOnPage  = pagedList.LastItemOnPage
            };

            ViewData["PaginatedListItem"] = paginatedListItem;
            ViewData["IsShowId"]          = true;
            var guete = BerechneRegelguete(model, aktiveMaschinenIds);
            ViewBag.Regelguete = guete;
            ViewBag.Fazit = Erkenntnisse(guete);

            return View("Index", modelView);
        }

        /// <summary>
        /// Übersetzt die Regelgüte in Aussagen für Nicht-Fachleute: je Maschine und Werkzeug
        /// „hält gut“ / „zu kalt“ / „schwankt“, mit dem Programm, bei dem es am schlechtesten läuft, und einem nächsten Schritt.
        /// </summary>
        private static List<Erkenntnis> Erkenntnisse(List<RegelgueteMaschine> guete)
        {
            var de = CultureInfo.GetCultureInfo("de-DE");
            var liste = new List<Erkenntnis>();
            foreach (var m in guete)
            {
                foreach (var (werkzeug, g, waehle) in new (string, Regelguete, Func<(string Programm, Regelguete Form, Regelguete Siegel), Regelguete>)[]
                         { ("Formwerkzeug", m.Form, p => p.Form), ("Siegelwerkzeug", m.Siegel, p => p.Siegel) })
                {
                    if (g.N == 0) continue;
                    var richtung = g.Mu < -0.5 ? $"im Schnitt {Math.Abs(g.Mu).ToString("0", de)} °C unter dem Sollwert"
                                 : g.Mu > 0.5 ? $"im Schnitt {g.Mu.ToString("0", de)} °C über dem Sollwert"
                                 : "im Schnitt genau auf dem Sollwert";
                    var schlechtestes = m.Programme.Where(p => waehle(p).N >= 100)
                        .OrderBy(p => waehle(p).AnteilImZiel).FirstOrDefault();
                    var e = new Erkenntnis
                    {
                        Stufe = g.Ampel,
                        Zahl = g.AnteilImZiel.ToString("0", de) + " %",
                        ZahlText = "der Zeit im Ziel",
                        Titel = $"{m.Maschine} · {werkzeug} {g.Urteil}",
                        Text = $"Die Temperatur liegt {richtung}. Zu kalt: {g.AnteilKalt.ToString("0", de)} % der Zeit, zu warm: {g.AnteilWarm.ToString("0", de)} %."
                    };
                    if (g.Ampel != ErkenntnisStufe.Gut)
                    {
                        var wo = schlechtestes.Programm != null && waehle(schlechtestes).AnteilImZiel < g.AnteilImZiel + 0.5
                            ? $" Am deutlichsten beim Programm {schlechtestes.Programm} (nur {waehle(schlechtestes).AnteilImZiel.ToString("0", de)} % im Ziel)."
                            : "";
                        e.Tun = (g.AnteilKalt > g.AnteilWarm
                                    ? $"Heizung und Temperaturfühler des {werkzeug}s prüfen – das Werkzeug erreicht den Sollwert oft nicht."
                                    : $"Regelung des {werkzeug}s prüfen lassen – es wird oft zu warm, das kostet Energie und kann die Siegelnaht schädigen.")
                                + wo;
                    }
                    liste.Add(e);
                }
            }
            return liste.OrderByDescending(e => e.Stufe).ToList();
        }

        /// <summary>Nach Start oder Sollwertwechsel so lange nicht werten (Aufheizen) – Kriterium der Masterarbeit.</summary>
        private const double AnlaufMinuten = 15;

        /// <summary>
        /// Regelgüte je Maschine, Werkzeug und Programm im Filterzeitraum – nur im eingeschwungenen Betrieb:
        /// Die ersten 15 Minuten nach einem Start (Lücke über 10 min) oder einem neuen Sollwert (≥ 5 K) zählen nicht,
        /// weil das Werkzeug dann noch aufheizt bzw. abkühlt. So bleibt das Ergebnis auch bei langen Zeiträumen aussagekräftig.
        /// Nur gültige Rohwerte (SiteHelper.IstGueltig/SollGueltig); Rohwerte in 1/10 °C.
        /// </summary>
        private List<RegelgueteMaschine> BerechneRegelguete(FilterModelView filter, List<long> aktiveIds)
        {
            var namen = DropDownListHelper.GetAktiveMaschinen(_context).ToDictionary(m => m.Id, m => m.Bezeichnung);
            var zeilen = _context.Temperaturdaten.AsNoTracking()
                .ImZeitraum(filter.DatumVon, filter.DatumBis)
                .FuerAktiveMaschinen(filter.MaschinenId, aktiveIds)
                .Where(x => x.Isstemp1 >= SiteHelper.IstMin && x.Isstemp1 <= SiteHelper.IstMax
                         && x.Isstemp2 >= SiteHelper.IstMin && x.Isstemp2 <= SiteHelper.IstMax
                         && x.Solltemp1 >= SiteHelper.SollMin && x.Solltemp1 <= SiteHelper.SollMax
                         && x.Solltemp2 >= SiteHelper.SollMin && x.Solltemp2 <= SiteHelper.SollMax)
                .OrderBy(x => x.MaschinenId).ThenBy(x => x.Timestamp)
                .Select(x => new { x.MaschinenId, x.Timestamp, x.PRnummer, x.Solltemp1, x.Isstemp1, x.Solltemp2, x.Isstemp2 })
                .AsEnumerable();

            var ergebnis = new Dictionary<long, (RegelgueteMaschine M, Dictionary<string, (Regelguete Form, Regelguete Siegel)> P)>();
            long? maschine = null;
            DateTime letzte = default, anlaufBis = default;
            int soll1 = 0, soll2 = 0;
            long alle = 0, imAnlauf = 0;

            foreach (var z in zeilen)
            {
                alle++;
                if (maschine != z.MaschinenId
                    || (z.Timestamp - letzte).TotalMinutes > 10
                    || Math.Abs(z.Solltemp1 - soll1) >= 50
                    || Math.Abs(z.Solltemp2 - soll2) >= 50)
                {
                    anlaufBis = z.Timestamp.AddMinutes(AnlaufMinuten);
                }
                maschine = z.MaschinenId;
                letzte = z.Timestamp;
                soll1 = z.Solltemp1;
                soll2 = z.Solltemp2;
                if (z.Timestamp < anlaufBis) { imAnlauf++; continue; }

                if (!ergebnis.TryGetValue(z.MaschinenId, out var e))
                {
                    e = (new RegelgueteMaschine { Maschine = namen.TryGetValue(z.MaschinenId, out var n) ? n : $"Maschine {z.MaschinenId}" },
                         new Dictionary<string, (Regelguete, Regelguete)>());
                    ergebnis[z.MaschinenId] = e;
                }
                var name = ProgrammnamenHelper.NameOderNummer(z.MaschinenId, z.PRnummer);
                if (!e.P.TryGetValue(name, out var p)) e.P[name] = p = (new Regelguete(), new Regelguete());

                var abw1 = (z.Isstemp1 - z.Solltemp1) / 10.0;   // Formwerkzeug
                var abw2 = (z.Isstemp2 - z.Solltemp2) / 10.0;   // Siegelwerkzeug
                e.M.Form.Werten(abw1); p.Form.Werten(abw1);
                e.M.Siegel.Werten(abw2); p.Siegel.Werten(abw2);
            }

            ViewBag.AnlaufAnteil = alle > 0 ? imAnlauf * 100.0 / alle : 0;
            return ergebnis.OrderBy(x => x.Key).Select(x =>
            {
                x.Value.M.Programme = x.Value.P.Select(p => (p.Key, p.Value.Form, p.Value.Siegel))
                    .OrderByDescending(p => p.Item2.N).ToList();
                return x.Value.M;
            }).ToList();
        }
    }
}
