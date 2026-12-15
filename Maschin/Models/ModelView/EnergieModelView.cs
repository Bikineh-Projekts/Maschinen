namespace MaschinenDataein.Models.ModelView
{
    /// <summary>
    /// Annahmen für die Energieabschätzung. In der Datenbank gibt es keine Strom- oder Energiemessung,
    /// deshalb wird aus Temperatur, Laufzeit, Takten und Abzuglänge gerechnet.
    /// VARIOVAC nennt für Primus/Multipower keine Heizleistung (nur auf Anfrage) –
    /// sobald echte Werte vorliegen (Typenschild, Schaltplan), hier eintragen.
    /// </summary>
    public static class EnergieAnnahmen
    {
        // ── Weg A: Heizung (Gesamtaufwand) ───────────────────────────────────
        /// <summary>Nennleistung Heizung Formwerkzeug in kW (Annahme).</summary>
        public const double HeizleistungFormKw = 3.0;
        /// <summary>Nennleistung Heizung Siegelwerkzeug in kW (Annahme).</summary>
        public const double HeizleistungSiegelKw = 3.0;
        /// <summary>Strompreis für die Euro-Schätzung (Annahme, €/kWh).</summary>
        public const double StrompreisEuroKwh = 0.25;
        /// <summary>Temperatur, die bei voller Heizleistung dauerhaft erreicht würde (°C).</summary>
        public const double VolllastTemperatur = 250.0;
        /// <summary>Hallentemperatur (°C).</summary>
        public const double Umgebung = 20.0;

        // ── Weg B: Folie (Nutzwärme) ─────────────────────────────────────────
        /// <summary>Folienbreite in m – Mitte des VARIOVAC-Bereichs 320–560 mm.</summary>
        public const double FolienbreiteM = 0.42;
        public const double UnterfolieDickeM = 200e-6;   // PA/PE-Verbund, 200 µm
        public const double UnterfolieDichte = 1000;     // kg/m³
        public const double UnterfolieWaerme = 1.9;      // kJ/(kg·K)
        public const double OberfolieDickeM = 75e-6;     // PET/PE-Verbund, 75 µm
        public const double OberfolieDichte = 1100;      // kg/m³
        public const double OberfolieWaerme = 1.6;       // kJ/(kg·K)
        /// <summary>Abzuglänge, falls für ein Programm keine Abzugsdaten vorliegen (m).</summary>
        public const double StandardAbzugM = 0.40;

        // ── Auswertung ───────────────────────────────────────────────────────
        /// <summary>Größere Lücken zwischen zwei Messwerten zählen nicht als Laufzeit (Minuten).</summary>
        public const double MaxLueckeMinuten = 10;
        /// <summary>Toleranzband für "in Toleranz" (Kelvin).</summary>
        public const double ToleranzK = 5;

        // ── Verluste: Stillstand und Standby ────────────────────────────────
        /// <summary>Stillstände länger als das zählen nicht (Maschine vermutlich ausgeschaltet), Minuten.</summary>
        public const double MaxStillstandMinuten = 240;
        /// <summary>Vorschlag: nach so vielen Minuten Stillstand auf Standby schalten.</summary>
        public const double StandbyNachMinuten = 15;
        /// <summary>Standby: beide Werkzeuge so viel kühler (K).</summary>
        public const double StandbyAbsenkungK = 50;
        /// <summary>Zeit zum Wiederaufheizen nach Standby, die nicht als Ersparnis zählt (Minuten).</summary>
        public const double WiederaufheizenMinuten = 10;
        /// <summary>Hochrechnung aufs Jahr: Produktionstage je Maschine.</summary>
        public const double ProduktionstageJeJahr = 220;
        /// <summary>Leistung, die Standby beider Werkzeuge spart (kW).</summary>
        public static double StandbyErsparnisKw
            => (HeizleistungFormKw + HeizleistungSiegelKw) * StandbyAbsenkungK / (VolllastTemperatur - Umgebung);

        /// <summary>Heizleistung (kW) bei einer Werkzeugtemperatur: linear zwischen Umgebung (0) und Volllast (Nennleistung).</summary>
        public static double Heizleistung(double nennKw, double istTemperatur)
            => nennKw * Math.Clamp((istTemperatur - Umgebung) / (VolllastTemperatur - Umgebung), 0, 1);

        /// <summary>Wärme, die eine Folienlänge von <paramref name="laengeM"/> bei <paramref name="temperatur"/> aufnimmt (kJ).</summary>
        public static double FolienWaerme(double laengeM, double dicke, double dichte, double waerme, double temperatur)
            => FolienbreiteM * laengeM * dicke * dichte * waerme * Math.Max(0, temperatur - Umgebung);
    }

    /// <summary>Eine Zeile der Energieauswertung: ein Monat, eine Maschine, ein Programm.</summary>
    public class EnergieZeile
    {
        /// <summary>Erster Tag des Monats.</summary>
        public DateTime Tag { get; set; }
        /// <summary>Tage, an denen das Programm getaktet hat.</summary>
        public HashSet<DateTime> Tage { get; } = new();
        public int ProduktionsTage => Tage.Count;
        public long MaschinenId { get; set; }
        public string Maschine { get; set; } = "";
        public int PRnummer { get; set; }
        public string Programm { get; set; } = "";

        public double BetriebsSekunden { get; set; }
        public long Takte { get; set; }
        public long Packungen { get; set; }
        public double AbzugM { get; set; } = EnergieAnnahmen.StandardAbzugM;
        public bool AbzugGeschaetzt { get; set; } = true;

        // Temperatur-Summen (°C) für Mittelwerte
        public int Messwerte { get; set; }
        public double SummeSoll1 { get; set; }
        public double SummeIst1 { get; set; }
        public double SummeSoll2 { get; set; }
        public double SummeIst2 { get; set; }
        public double SummeAbsAbweichung { get; set; }
        public double MaxAbsAbweichung { get; set; }
        public int InToleranz { get; set; }

        /// <summary>Mittlere Ist-Temperaturen der Maschine aus allen Messungen – Ersatz, wenn an diesem Tag keine Temperatur gemessen wurde.</summary>
        public double? ErsatzIst1 { get; set; }
        public double? ErsatzIst2 { get; set; }

        public bool HatTemperatur => Messwerte > 0;
        public double Soll1 => HatTemperatur ? SummeSoll1 / Messwerte : 0;
        public double Ist1 => HatTemperatur ? SummeIst1 / Messwerte : 0;
        public double Soll2 => HatTemperatur ? SummeSoll2 / Messwerte : 0;
        public double Ist2 => HatTemperatur ? SummeIst2 / Messwerte : 0;
        public double Abweichung1 => Ist1 - Soll1;
        public double Abweichung2 => Ist2 - Soll2;
        /// <summary>Mittlere Abweichung beider Werkzeuge als Betrag (K).</summary>
        public double MittelAbsAbweichung => HatTemperatur ? SummeAbsAbweichung / (2.0 * Messwerte) : 0;
        /// <summary>Anteil der Messwerte (beide Werkzeuge) innerhalb ±ToleranzK, in Prozent.</summary>
        public double AnteilInToleranz => HatTemperatur ? InToleranz * 100.0 / (2.0 * Messwerte) : 0;

        public double Betriebsstunden => BetriebsSekunden / 3600.0;

        /// <summary>Temperatur, mit der die Energie gerechnet wird: gemessen, sonst Mittelwert der Maschine.</summary>
        public double? EnergieIst1 => HatTemperatur ? Ist1 : ErsatzIst1;
        public double? EnergieIst2 => HatTemperatur ? Ist2 : ErsatzIst2;
        public bool TemperaturGeschaetzt => !HatTemperatur && ErsatzIst1.HasValue;
        public bool EnergieBerechenbar => EnergieIst1.HasValue && EnergieIst2.HasValue;

        /// <summary>Weg A: Heizenergie beider Werkzeuge während der Laufzeit (kJ).</summary>
        public double HeizenergieFormKj => EnergieIst1 is double t ? EnergieAnnahmen.Heizleistung(EnergieAnnahmen.HeizleistungFormKw, t) * BetriebsSekunden : 0;
        public double HeizenergieSiegelKj => EnergieIst2 is double t ? EnergieAnnahmen.Heizleistung(EnergieAnnahmen.HeizleistungSiegelKw, t) * BetriebsSekunden : 0;
        public double HeizenergieKj => HeizenergieFormKj + HeizenergieSiegelKj;

        /// <summary>Weg B: Wärme, die die Folie selbst aufnimmt (kJ).</summary>
        public double FolienwaermeKj => EnergieBerechenbar
            ? Takte * (EnergieAnnahmen.FolienWaerme(AbzugM, EnergieAnnahmen.UnterfolieDickeM, EnergieAnnahmen.UnterfolieDichte, EnergieAnnahmen.UnterfolieWaerme, EnergieIst1!.Value)
                     + EnergieAnnahmen.FolienWaerme(AbzugM, EnergieAnnahmen.OberfolieDickeM, EnergieAnnahmen.OberfolieDichte, EnergieAnnahmen.OberfolieWaerme, EnergieIst2!.Value))
            : 0;

        public double? KjJePackung => Packungen > 0 && HeizenergieKj > 0 ? HeizenergieKj / Packungen : null;
    }

    /// <summary>Zusammenfassung je Programm über den ganzen Zeitraum.</summary>
    public class EnergieProgramm
    {
        public string Programm { get; set; } = "";
        public string Maschine { get; set; } = "";
        public double Betriebsstunden { get; set; }
        public long Takte { get; set; }
        public long Packungen { get; set; }
        public double HeizenergieKj { get; set; }
        public double FolienwaermeKj { get; set; }
        public double Soll1 { get; set; }
        public double Ist1 { get; set; }
        public double Soll2 { get; set; }
        public double Ist2 { get; set; }
        public double MittelAbsAbweichung { get; set; }
        public double MaxAbsAbweichung { get; set; }
        public double AnteilInToleranz { get; set; }
        public double? ErsatzIst1 { get; set; }
        public double? ErsatzIst2 { get; set; }
        /// <summary>Anzahl Temperatur-Messwerte – 0 heißt: Temperaturen nur geschätzt.</summary>
        public int Messwerte { get; set; }
        public double? KjJePackung => Packungen > 0 && HeizenergieKj > 0 ? HeizenergieKj / Packungen : null;
    }

    public class EnergieModelView
    {
        public DateTime Von { get; set; }
        public DateTime Bis { get; set; }
        public List<EnergieZeile> Zeilen { get; set; } = new();
        public List<EnergieProgramm> Programme { get; set; } = new();
        /// <summary>Neuester Temperaturdatensatz – als Hinweis, wenn der Zeitraum leer ist.</summary>
        public DateTime? LetzteDaten { get; set; }
        public Energieverlust Verlust { get; set; } = new();

        public bool HatDaten => Zeilen.Any(z => z.HatTemperatur || z.Takte > 0);
        public bool HatGemesseneTemperatur => Zeilen.Any(z => z.HatTemperatur);
        public bool HatGeschaetzteTemperatur => Zeilen.Any(z => z.TemperaturGeschaetzt);
        public double HeizenergieKj => Zeilen.Sum(z => z.HeizenergieKj);
        public double FolienwaermeKj => Zeilen.Sum(z => z.FolienwaermeKj);
        public long Packungen => Zeilen.Sum(z => z.Packungen);
        public double? NutzanteilProzent => HeizenergieKj > 0 ? FolienwaermeKj * 100.0 / HeizenergieKj : null;
        public double? KjJePackung => Packungen > 0 && HeizenergieKj > 0 ? HeizenergieKj / Packungen : null;

        public double MittelAbsAbweichung
        {
            get
            {
                var n = Zeilen.Sum(z => z.Messwerte);
                return n > 0 ? Zeilen.Sum(z => z.SummeAbsAbweichung) / (2.0 * n) : 0;
            }
        }

        public double AnteilInToleranz
        {
            get
            {
                var n = Zeilen.Sum(z => z.Messwerte);
                return n > 0 ? Zeilen.Sum(z => z.InToleranz) * 100.0 / (2.0 * n) : 0;
            }
        }
    }

    /// <summary>Ein Stillstand im heißen Zustand: Lücke zwischen zwei Takten über 10 Min. am selben Tag.</summary>
    public record Stillstand(long MaschinenId, DateTime Start, double Minuten, bool Programmwechsel, double WarmhalteKw);

    /// <summary>Umstellung des Siegelwerkzeugs auf einen neuen Sollwert; Minuten = null, wenn der Wert nicht erreicht wurde.</summary>
    public record Umstellung(long MaschinenId, DateTime Start, double VonGrad, double NachGrad, double? Minuten)
    {
        public bool Aufheizen => NachGrad > VonGrad;
    }

    /// <summary>
    /// Wo geht Energie verloren? Heißer Stillstand (Pausen, Warten, Störungen), Programmwechsel und das Umstellen
    /// der Werkzeugtemperatur – alles aus Leistungs- und Temperaturdaten im gewählten Zeitraum.
    /// </summary>
    public class Energieverlust
    {
        public double ProduktionsStunden { get; set; }
        public HashSet<(long, DateTime)> Maschinentage { get; } = new();
        public List<Stillstand> Stillstaende { get; } = new();
        /// <summary>Minuten zwischen letztem Takt des alten und erstem Takt des neuen Programms.</summary>
        public List<double> Wechsel { get; } = new();
        public List<Umstellung> Umstellungen { get; } = new();
        /// <summary>Stunden heißer Stillstand je Wochentag (0 = Montag) und Stunde.</summary>
        public double[,] Wochenraster { get; } = new double[7, 24];
        /// <summary>Monat + Maschine → (produziert h, heiß ohne Produktion h).</summary>
        public SortedDictionary<(DateTime Monat, string Maschine), (double Produktion, double Stillstand)> JeMonat { get; } = new();

        public double StillstandStunden => Stillstaende.Sum(s => s.Minuten) / 60;
        public double AnteilStillstand => ProduktionsStunden + StillstandStunden > 0 ? StillstandStunden * 100 / (ProduktionsStunden + StillstandStunden) : 0;
        public double StillstandKwh => Stillstaende.Sum(s => s.Minuten / 60 * s.WarmhalteKw);
        public double StandbyErsparnisKwh => Stillstaende.Sum(s =>
            Math.Max(0, s.Minuten - EnergieAnnahmen.StandbyNachMinuten - EnergieAnnahmen.WiederaufheizenMinuten) / 60 * EnergieAnnahmen.StandbyErsparnisKw);
        public double ErsparnisJahrKwh => Maschinentage.Count > 0
            ? StandbyErsparnisKwh / Maschinentage.Count * EnergieAnnahmen.ProduktionstageJeJahr * Math.Max(1, Maschinentage.Select(m => m.Item1).Distinct().Count())
            : 0;

        public static double Median(IEnumerable<double> werte)
        {
            var l = werte.OrderBy(x => x).ToList();
            if (l.Count == 0) return 0;
            return l.Count % 2 == 1 ? l[l.Count / 2] : (l[l.Count / 2 - 1] + l[l.Count / 2]) / 2;
        }

        public double WechselMedian => Median(Wechsel);
        public double WechselStunden => Wechsel.Count * WechselMedian / 60;
        public double? AufheizenMedian => Umstellungen.Any(u => u.Aufheizen && u.Minuten.HasValue) ? Median(Umstellungen.Where(u => u.Aufheizen && u.Minuten.HasValue).Select(u => u.Minuten!.Value)) : null;
        public double? AbkuehlenMedian => Umstellungen.Any(u => !u.Aufheizen && u.Minuten.HasValue) ? Median(Umstellungen.Where(u => !u.Aufheizen && u.Minuten.HasValue).Select(u => u.Minuten!.Value)) : null;
        public double AbkuehlenNichtErreicht => Umstellungen.Count(u => !u.Aufheizen) is int n && n > 0 ? Umstellungen.Count(u => !u.Aufheizen && !u.Minuten.HasValue) * 100.0 / n : 0;

        /// <summary>Stunde mit dem meisten heißen Stillstand über alle Wochentage.</summary>
        public int? SpitzenStunde
        {
            get
            {
                if (Stillstaende.Count == 0) return null;
                var best = -1; var max = 0.0;
                for (var h = 0; h < 24; h++)
                {
                    var summe = 0.0;
                    for (var t = 0; t < 7; t++) summe += Wochenraster[t, h];
                    if (summe > max) { max = summe; best = h; }
                }
                return best >= 0 ? best : null;
            }
        }

        public void StillstandHinzufuegen(Stillstand s, string maschine)
        {
            Stillstaende.Add(s);
            for (var t = s.Start; t < s.Start.AddMinutes(s.Minuten); t = t.AddMinutes(5))
            {
                var tag = ((int)t.DayOfWeek + 6) % 7;
                Wochenraster[tag, t.Hour] += 5.0 / 60;
            }
            var k = (new DateTime(s.Start.Year, s.Start.Month, 1), maschine);
            var w = JeMonat.GetValueOrDefault(k);
            JeMonat[k] = (w.Produktion, w.Stillstand + s.Minuten / 60);
        }

        public void ProduktionHinzufuegen(DateTime zeit, string maschine, double sekunden)
        {
            ProduktionsStunden += sekunden / 3600;
            var k = (new DateTime(zeit.Year, zeit.Month, 1), maschine);
            var w = JeMonat.GetValueOrDefault(k);
            JeMonat[k] = (w.Produktion + sekunden / 3600, w.Stillstand);
        }
    }
}