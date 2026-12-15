namespace MaschinenDataein.Models.ModelView
{
    /// <summary>
    /// Regelgüte der Werkzeugtemperatur: Verteilung der Abweichung Ist − Soll, Normalverteilung (μ, σ)
    /// und Prozessfähigkeit Cpk gegen das Toleranzband der Masterarbeit (±10 K).
    /// Cpk = min(OTG − μ, μ − UTG) / 3σ  →  ≥ 1,33 fähig, 1,0–1,33 bedingt, &lt; 1,0 nicht fähig.
    /// </summary>
    public class Regelguete
    {
        public const double Toleranz = 10;        // ±10 K (Kriterium der Masterarbeit)
        public const double Klasse = 2;           // Histogramm: 2-K-Klassen
        public const double Spanne = 30;          // dargestellt: −30 … +30 K

        public long N { get; set; }
        public double Summe { get; set; }
        public double Quadratsumme { get; set; }
        public long InToleranz5 { get; set; }
        /// <summary>Messwerte mehr als 5 K unter bzw. über dem Sollwert.</summary>
        public long ZuKalt { get; set; }
        public long ZuWarm { get; set; }
        /// <summary>Häufigkeit je Klasse, Schlüssel = Klassenanfang in K (−30, −28, … 28).</summary>
        public Dictionary<int, long> Klassen { get; set; } = new();

        public double Mu => N > 0 ? Summe / N : 0;
        public double Sigma => N > 1 ? Math.Sqrt(Math.Max(0, (Quadratsumme - N * Mu * Mu) / (N - 1))) : 0;
        public double? Cpk => N > 1 && Sigma > 0.01 ? Math.Min(Toleranz - Mu, Mu + Toleranz) / (3 * Sigma) : null;
        public double AnteilInToleranz5 => N > 0 ? InToleranz5 * 100.0 / N : 0;
        public double AnteilKalt => N > 0 ? ZuKalt * 100.0 / N : 0;
        public double AnteilWarm => N > 0 ? ZuWarm * 100.0 / N : 0;

        /// <summary>Ampel für Laien: Anteil der Zeit im Zielbereich ±5 K.</summary>
        public ErkenntnisStufe Ampel => N == 0 ? ErkenntnisStufe.Info
            : AnteilInToleranz5 >= 90 ? ErkenntnisStufe.Gut
            : AnteilInToleranz5 >= 70 ? ErkenntnisStufe.Mittel
            : ErkenntnisStufe.Schlecht;

        /// <summary>Kurzurteil in Alltagssprache.</summary>
        public string Urteil => N == 0 ? "keine Messwerte"
            : AnteilInToleranz5 >= 90 ? "hält die Temperatur gut"
            : AnteilKalt > AnteilWarm * 2 ? (AnteilInToleranz5 >= 70 ? "oft etwas zu kalt" : "meist zu kalt")
            : AnteilWarm > AnteilKalt * 2 ? (AnteilInToleranz5 >= 70 ? "oft etwas zu warm" : "meist zu warm")
            : AnteilInToleranz5 >= 70 ? "schwankt etwas" : "schwankt stark";

        public string Stufe => Cpk switch
        {
            null => "neutral",
            >= 1.33 => "gut",
            >= 1.0 => "mittel",
            _ => "schlecht"
        };
        public string StufeText => Cpk switch
        {
            null => "zu wenig Messwerte",
            >= 1.33 => "fähig",
            >= 1.0 => "bedingt fähig",
            _ => "nicht fähig"
        };

        public void Hinzufuegen(Regelguete andere)
        {
            N += andere.N;
            Summe += andere.Summe;
            Quadratsumme += andere.Quadratsumme;
            InToleranz5 += andere.InToleranz5;
            ZuKalt += andere.ZuKalt;
            ZuWarm += andere.ZuWarm;
            foreach (var (k, v) in andere.Klassen) Klassen[k] = Klassen.GetValueOrDefault(k) + v;
        }
    }

    public class RegelgueteMaschine
    {
        public string Maschine { get; set; } = "";
        public Regelguete Form { get; set; } = new();
        public Regelguete Siegel { get; set; } = new();
        public List<(string Programm, Regelguete Form, Regelguete Siegel)> Programme { get; set; } = new();
    }
}
