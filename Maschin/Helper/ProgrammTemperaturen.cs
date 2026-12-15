namespace MaschinenDataein.Helper
{
    /// <summary>
    /// Solltemperaturen je Programm (Formwerkzeug / Siegelwerkzeug, °C) für den Reihenfolge-Vorschlag,
    /// falls im gewählten Zeitraum keine Temperaturdaten vorliegen. Werte in der Datenbank haben Vorrang.
    /// Quelle: Median der Sollwerte aus den Messdaten der Masterarbeit (22.11.2024 – 08.05.2025,
    /// Temperaturdaten.csv). Nur KOCHSCHINK und 6.2 GAS HF kamen dort nicht vor → Annahme.
    /// </summary>
    public static class ProgrammTemperaturen
    {
        private static readonly Dictionary<string, (double Form, double Siegel, bool Gemessen)> _werte = new(StringComparer.OrdinalIgnoreCase)
        {
            { "1KG VAC",     (90, 160, true) },
            { "3.2 VAC",     (90, 175, true) },
            { "3.2 ASP",     (123, 131, true) },
            { "GRILLFLEI",   (90, 160, true) },
            { "LEBERWURST",  (90, 160, true) },
            { "ZEBERKA",     (90, 160, true) },
            { "SCHRAEGSCH",  (115, 140, true) },
            { "CKER 8X25G",  (115, 140, true) },
            { "KOCHSCHINK",  (100, 150, false) },
            { "6.2 GAS HF",  (110, 170, false) },
        };

        public static (double Form, double Siegel)? Annahme(string programm)
            => _werte.TryGetValue(programm.Trim(), out var t) ? (t.Form, t.Siegel) : null;

        /// <summary>true, wenn der hinterlegte Wert aus den Messdaten der Masterarbeit stammt.</summary>
        public static bool AusMessdaten(string programm)
            => _werte.TryGetValue(programm.Trim(), out var t) && t.Gemessen;
    }
}
