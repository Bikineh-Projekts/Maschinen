namespace MaschinenDataein.Models.ModelView
{
    /// <summary>Bewertung einer Zone bzw. des aktuellen Werts auf einer Messuhr.</summary>
    public enum MessuhrStufe { Gut, Mittel, Schlecht, Neutral }

    /// <summary>
    /// Halbkreis-Messuhr (Tacho) für die Übersicht: farbige Zonen grün/gelb/rot, Zeiger auf dem Ist-Wert,
    /// Wert groß in der Mitte und eine kurze Erklärung darunter. Gezeichnet vom Partial _Messuhr.
    /// </summary>
    public class MessuhrModel
    {
        public string Titel { get; set; } = "";
        /// <summary>Angezeigter Wert, z. B. "3.671" oder "114,3 °C".</summary>
        public string Wert { get; set; } = "";
        /// <summary>Kurze Erklärung unter der Uhr.</summary>
        public string Erklaerung { get; set; } = "";
        public string MinText { get; set; } = "";
        public string MaxText { get; set; } = "";
        public double Min { get; set; }
        public double Max { get; set; }
        public double Ist { get; set; }
        /// <summary>Optionaler Sollwert – als Strich auf dem Bogen.</summary>
        public double? Soll { get; set; }
        public MessuhrStufe Stufe { get; set; } = MessuhrStufe.Neutral;
        public List<(double Von, double Bis, MessuhrStufe Stufe)> Zonen { get; set; } = new();

        public string StufeText => Stufe switch
        {
            MessuhrStufe.Gut => "gut",
            MessuhrStufe.Mittel => "mittel",
            MessuhrStufe.Schlecht => "schlecht",
            _ => ""
        };

        /// <summary>Temperatur-Uhr: Soll ± 30 K, grün bis ±5 K, gelb bis ±15 K, darüber rot.</summary>
        public static MessuhrModel Temperatur(string titel, decimal ist, decimal soll, System.Globalization.CultureInfo de)
        {
            double s = (double)soll, i = (double)ist, abw = i - s, betrag = Math.Abs(abw);
            double g = (double)MaschinenKachel.ToleranzWarnungK, k = (double)MaschinenKachel.ToleranzKritischK, spanne = 30;
            var stufe = betrag >= k ? MessuhrStufe.Schlecht : betrag >= g ? MessuhrStufe.Mittel : MessuhrStufe.Gut;
            var vorzeichen = abw > 0.05 ? "+" : abw < -0.05 ? "−" : "±";
            return new MessuhrModel
            {
                Titel = titel,
                Wert = i.ToString("0.0", de) + " °C",
                Min = s - spanne,
                Max = s + spanne,
                Ist = i,
                Soll = s,
                MinText = "−30 K",
                MaxText = "+30 K",
                Stufe = stufe,
                Zonen = new()
                {
                    (s - spanne, s - k, MessuhrStufe.Schlecht),
                    (s - k, s - g, MessuhrStufe.Mittel),
                    (s - g, s + g, MessuhrStufe.Gut),
                    (s + g, s + k, MessuhrStufe.Mittel),
                    (s + k, s + spanne, MessuhrStufe.Schlecht)
                },
                Erklaerung = $"Soll {s.ToString("0.0", de)} °C · {vorzeichen}{betrag.ToString("0.0", de)} K"
            };
        }

        /// <summary>
        /// Packungen-Uhr: gemessen an der Planung (Soll-Menge) oder, ohne Planung, am üblichen Tageswert der Maschine.
        /// Ab 90 % grün, ab 60 % gelb, darunter rot.
        /// </summary>
        public static MessuhrModel Packungen(long packungen, double? referenz, string referenzText, System.Globalization.CultureInfo de)
        {
            var uhr = new MessuhrModel
            {
                Titel = "Packungen",
                Wert = packungen.ToString("N0", de),
                Ist = packungen,
                Min = 0,
                MinText = "0"
            };

            if (referenz is double r && r > 0)
            {
                var anteil = packungen / r;
                uhr.Max = Math.Max(r * 1.25, packungen * 1.05);
                uhr.Soll = r;
                uhr.MaxText = uhr.Max.ToString("N0", de);
                uhr.Stufe = anteil >= .9 ? MessuhrStufe.Gut : anteil >= .6 ? MessuhrStufe.Mittel : MessuhrStufe.Schlecht;
                uhr.Zonen = new()
                {
                    (0, r * .6, MessuhrStufe.Schlecht),
                    (r * .6, r * .9, MessuhrStufe.Mittel),
                    (r * .9, uhr.Max, MessuhrStufe.Gut)
                };
                uhr.Erklaerung = $"{(anteil * 100).ToString("0", de)} % {referenzText} ({r.ToString("N0", de)})";
            }
            else
            {
                uhr.Max = Math.Max(1, packungen * 1.25);
                uhr.MaxText = uhr.Max.ToString("N0", de);
                uhr.Zonen = new() { (0, uhr.Max, MessuhrStufe.Neutral) };
                uhr.Erklaerung = "Noch kein Vergleichswert vorhanden";
            }
            return uhr;
        }
    }
}
