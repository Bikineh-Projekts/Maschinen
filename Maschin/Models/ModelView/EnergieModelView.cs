namespace MaschinenDataein.Models.ModelView
{
    /// <summary>
    /// Annahmen der Energieschätzung. Es gibt keinen Stromzähler an den Maschinen – sobald echte Werte
    /// (Typenschild, Messung) bekannt sind, nur hier eintragen.
    /// </summary>
    public static class EnergieAnnahmen
    {
        /// <summary>Nennleistung der Heizung des Formwerkzeugs (kW).</summary>
        public const double HeizleistungFormKw = 3.0;
        /// <summary>Nennleistung der Heizung des Siegelwerkzeugs (kW).</summary>
        public const double HeizleistungSiegelKw = 3.0;
        /// <summary>Strompreis für die Euro-Schätzung (€/kWh).</summary>
        public const double StrompreisEuroKwh = 0.25;
        /// <summary>Temperatur, bei der die Heizung dauerhaft mit voller Leistung läuft (°C).</summary>
        public const double VolllastTemperatur = 250.0;
        /// <summary>Hallentemperatur (°C).</summary>
        public const double Umgebung = 20.0;

        /// <summary>Lücken zwischen zwei Takten über so viele Minuten zählen nicht als Laufzeit (Stillstand).</summary>
        public const double MaxLueckeMinuten = 10;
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

        /// <summary>Heizleistung (kW) bei einer Werkzeugtemperatur: linear zwischen Umgebung (0) und Volllast (Nennleistung).</summary>
        public static double Heizleistung(double nennKw, double istTemperatur)
            => nennKw * Math.Clamp((istTemperatur - Umgebung) / (VolllastTemperatur - Umgebung), 0, 1);

        /// <summary>Leistung beider Werkzeuge bei den gegebenen Temperaturen (kW).</summary>
        public static double HeizleistungBeide(double form, double siegel)
            => Heizleistung(HeizleistungFormKw, form) + Heizleistung(HeizleistungSiegelKw, siegel);

        /// <summary>Leistung, die Standby beider Werkzeuge spart (kW).</summary>
        public static double StandbyErsparnisKw
            => (HeizleistungFormKw + HeizleistungSiegelKw) * StandbyAbsenkungK / (VolllastTemperatur - Umgebung);
    }

    /// <summary>Eine Zeile der Energieauswertung: ein Monat, eine Maschine, ein Programm.</summary>
    public class EnergieZeile
    {
        /// <summary>Erster Tag des Monats.</summary>
        public DateTime Tag { get; set; }
        public long MaschinenId { get; set; }
        public string Maschine { get; set; } = "";
        public string Programm { get; set; } = "";

        public double BetriebsSekunden { get; set; }
        public long Takte { get; set; }
        public long Packungen { get; set; }

        // Gemessene Ist-Temperaturen (°C) im Monat
        public int Messwerte { get; set; }
        public double SummeIst1 { get; set; }
        public double SummeIst2 { get; set; }

        /// <summary>Mittlere Ist-Temperaturen der Maschine aus allen Messungen – Ersatz, wenn im Monat nicht gemessen wurde.</summary>
        public double? ErsatzIst1 { get; set; }
        public double? ErsatzIst2 { get; set; }

        public bool HatTemperatur => Messwerte > 0;
        public double Betriebsstunden => BetriebsSekunden / 3600.0;

        /// <summary>Temperatur, mit der die Energie gerechnet wird: gemessen, sonst Mittelwert der Maschine.</summary>
        public double? Form => HatTemperatur ? SummeIst1 / Messwerte : ErsatzIst1;
        public double? Siegel => HatTemperatur ? SummeIst2 / Messwerte : ErsatzIst2;

        /// <summary>Heizenergie beider Werkzeuge während der Laufzeit (kJ = kW · s).</summary>
        public double HeizenergieKj => Form is double f && Siegel is double s
            ? EnergieAnnahmen.HeizleistungBeide(f, s) * BetriebsSekunden
            : 0;
    }

    /// <summary>Zusammenfassung je Programm über den ganzen Zeitraum.</summary>
    public class EnergieProgramm
    {
        public string Programm { get; set; } = "";
        public string Maschine { get; set; } = "";
        public double Betriebsstunden { get; set; }
        public long Packungen { get; set; }
        public double HeizenergieKj { get; set; }
        /// <summary>Mittlere Werkzeugtemperaturen (°C), nach Laufzeit gewichtet.</summary>
        public double? Form { get; set; }
        public double? Siegel { get; set; }
        /// <summary>false = im Zeitraum nicht gemessen, Mittelwert der Maschine verwendet.</summary>
        public bool Gemessen { get; set; }

        public double? KjJePackung => Packungen > 0 && HeizenergieKj > 0 ? HeizenergieKj / Packungen : null;
    }

    public class EnergieModelView
    {
        public DateTime Von { get; set; }
        public DateTime Bis { get; set; }
        public List<EnergieZeile> Zeilen { get; set; } = new();
        public List<EnergieProgramm> Programme { get; set; } = new();
        /// <summary>Neuester Datensatz – als Hinweis, wenn der Zeitraum leer ist.</summary>
        public DateTime? LetzteDaten { get; set; }
        public Energieverlust Verlust { get; set; } = new();

        public bool HatDaten => Zeilen.Any(z => z.Takte > 0);
        public double HeizenergieKj => Zeilen.Sum(z => z.HeizenergieKj);
        public long Packungen => Zeilen.Sum(z => z.Packungen);
        public double? KjJePackung => Packungen > 0 && HeizenergieKj > 0 ? HeizenergieKj / Packungen : null;
    }

    /// <summary>Ein Stillstand im heißen Zustand: Lücke zwischen zwei Takten über 10 Min. am selben Tag.</summary>
    public record Stillstand(long MaschinenId, DateTime Start, double Minuten, double WarmhalteKw);

    /// <summary>
    /// Wo geht Energie verloren? Heißer Stillstand (Pausen, Warten, Störungen) aus den Leistungsdaten im gewählten Zeitraum.
    /// </summary>
    public class Energieverlust
    {
        public double ProduktionsStunden { get; set; }
        public HashSet<(long MaschinenId, DateTime Tag)> Maschinentage { get; } = new();
        public List<Stillstand> Stillstaende { get; } = new();
        /// <summary>Stunden heißer Stillstand je Stunde des Tages (0–23).</summary>
        public double[] JeStunde { get; } = new double[24];
        /// <summary>Monat + Maschine → (produziert h, heiß ohne Produktion h).</summary>
        public SortedDictionary<(DateTime Monat, string Maschine), (double Produktion, double Stillstand)> JeMonat { get; } = new();

        public double StillstandStunden => Stillstaende.Sum(s => s.Minuten) / 60;
        public double AnteilStillstand => ProduktionsStunden + StillstandStunden > 0 ? StillstandStunden * 100 / (ProduktionsStunden + StillstandStunden) : 0;
        public double StillstandKwh => Stillstaende.Sum(s => s.Minuten / 60 * s.WarmhalteKw);
        public double StandbyErsparnisKwh => Stillstaende.Sum(s =>
            Math.Max(0, s.Minuten - EnergieAnnahmen.StandbyNachMinuten - EnergieAnnahmen.WiederaufheizenMinuten) / 60 * EnergieAnnahmen.StandbyErsparnisKw);
        public double ErsparnisJahrKwh => Maschinentage.Count > 0
            ? StandbyErsparnisKwh / Maschinentage.Count * EnergieAnnahmen.ProduktionstageJeJahr * Maschinentage.Select(m => m.MaschinenId).Distinct().Count()
            : 0;

        /// <summary>Stunde des Tages mit dem meisten heißen Stillstand.</summary>
        public int? SpitzenStunde => Stillstaende.Count == 0 ? null : Array.IndexOf(JeStunde, JeStunde.Max());

        public void StillstandHinzufuegen(Stillstand s, string maschine)
        {
            Stillstaende.Add(s);
            for (var t = s.Start; t < s.Start.AddMinutes(s.Minuten); t = t.AddMinutes(5))
                JeStunde[t.Hour] += 5.0 / 60;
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
