namespace MaschinenDataein.Helper
{
    /// <summary>
    /// Solltemperaturen je Programm (Formwerkzeug / Siegelwerkzeug, °C) für den Reihenfolge-Vorschlag.
    /// Gemessene Werte aus der Tabelle Temperaturdaten haben immer Vorrang.
    /// Die Werte hier sind ANNAHMEN (plausibel nach Produktart: Vakuum ~140 °C, Gas/HF 150–170 °C,
    /// weiche Produkte niedriger) – bitte durch die echten Werte vom Bedienpanel ersetzen.
    /// </summary>
    public static class ProgrammTemperaturen
    {
        private static readonly Dictionary<string, (double Form, double Siegel)> _annahmen = new(StringComparer.OrdinalIgnoreCase)
        {
            { "1KG VAC",     (105, 140) },
            { "3.2 VAC",     (115, 140) },
            { "3.2 ASP",     (110, 150) },
            { "GRILLFLEI",   (110, 145) },
            { "LEBERWURST",  (95, 130) },
            { "ZEBERKA",     (100, 135) },
            { "SCHRAEGSCH",  (90, 180) },
            { "CKER 8X25G",  (95, 160) },
            { "KOCHSCHINK",  (100, 150) },
            { "6.2 GAS HF",  (110, 170) },
        };

        public static (double Form, double Siegel)? Annahme(string programm)
            => _annahmen.TryGetValue(programm.Trim(), out var t) ? t : null;
    }
}
