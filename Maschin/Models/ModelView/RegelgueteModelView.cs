namespace MaschinenDataein.Models.ModelView
{
    /// <summary>
    /// Wie gut hält die Regelung eines Werkzeugs den Sollwert? Abweichung Ist − Soll im laufenden Betrieb:
    /// Anteil der Zeit im Ziel (±5 K), zu kalt / zu warm, Mittelwert μ und Schwankung σ.
    /// </summary>
    public class Regelguete
    {
        /// <summary>Zielbereich: höchstens so viele Kelvin neben dem Sollwert.</summary>
        public const double Ziel = 5;

        public long N { get; set; }
        public double Summe { get; set; }
        public double Quadratsumme { get; set; }
        public long ImZiel { get; set; }
        public long ZuKalt { get; set; }
        public long ZuWarm { get; set; }

        /// <summary>Eine Abweichung Ist − Soll (K) werten.</summary>
        public void Werten(double abweichung)
        {
            N++;
            Summe += abweichung;
            Quadratsumme += abweichung * abweichung;
            if (abweichung < -Ziel) ZuKalt++;
            else if (abweichung > Ziel) ZuWarm++;
            else ImZiel++;
        }

        public double Mu => N > 0 ? Summe / N : 0;
        public double Sigma => N > 1 ? Math.Sqrt(Math.Max(0, (Quadratsumme - N * Mu * Mu) / (N - 1))) : 0;
        public double AnteilImZiel => N > 0 ? ImZiel * 100.0 / N : 0;
        public double AnteilKalt => N > 0 ? ZuKalt * 100.0 / N : 0;
        public double AnteilWarm => N > 0 ? ZuWarm * 100.0 / N : 0;

        /// <summary>Ampel: Anteil der Zeit im Ziel.</summary>
        public ErkenntnisStufe Ampel => N == 0 ? ErkenntnisStufe.Info
            : AnteilImZiel >= 90 ? ErkenntnisStufe.Gut
            : AnteilImZiel >= 70 ? ErkenntnisStufe.Mittel
            : ErkenntnisStufe.Schlecht;

        /// <summary>Kurzurteil in Alltagssprache.</summary>
        public string Urteil => N == 0 ? "keine Messwerte"
            : AnteilImZiel >= 90 ? "hält die Temperatur gut"
            : AnteilKalt > AnteilWarm * 2 ? (AnteilImZiel >= 70 ? "oft etwas zu kalt" : "meist zu kalt")
            : AnteilWarm > AnteilKalt * 2 ? (AnteilImZiel >= 70 ? "oft etwas zu warm" : "meist zu warm")
            : AnteilImZiel >= 70 ? "schwankt etwas" : "schwankt stark";
    }

    public class RegelgueteMaschine
    {
        public string Maschine { get; set; } = "";
        public Regelguete Form { get; set; } = new();
        public Regelguete Siegel { get; set; } = new();
        public List<(string Programm, Regelguete Form, Regelguete Siegel)> Programme { get; set; } = new();
    }
}
