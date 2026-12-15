namespace MaschinenDataein.Helper
{
    /// <summary>
    /// Temperaturen: Die Steuerung liefert alle Werte (Solltemp1/2, Isstemp1/2) in 1/10 °C, z. B. 1400 = 140,0 °C.
    /// Ungültige Rohwerte werden nicht umgerechnet, sondern weggelassen:
    /// 10000 = Fühler liefert nicht, Sollwerte unter 50 °C entstehen kurz beim Programmwechsel.
    /// Temperaturen deshalb immer über diese Methoden prüfen und umrechnen.
    /// </summary>
    public static class SiteHelper
    {
        /// <summary>Deutsche Zahlen- und Datumsformate (1.234,5) – unabhängig von der Sprache des Servers.</summary>
        public static readonly System.Globalization.CultureInfo De = System.Globalization.CultureInfo.GetCultureInfo("de-DE");

        public const int IstMin = 200, IstMax = 2600;     // 20–260 °C
        public const int SollMin = 500, SollMax = 2600;   // 50–260 °C

        public static bool IstGueltig(int rohwert) => rohwert >= IstMin && rohwert <= IstMax;
        public static bool SollGueltig(int rohwert) => rohwert >= SollMin && rohwert <= SollMax;

        /// <summary>Rohwert (1/10 °C) → °C.</summary>
        public static decimal Grad(int rohwert) => rohwert / 10m;

        /// <summary>Temperatur als Text mit einer Nachkommastelle, z. B. "100,0".</summary>
        public static string Text(decimal grad) => grad.ToString("0.0", De);
    }
}
