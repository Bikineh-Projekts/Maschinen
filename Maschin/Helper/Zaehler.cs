namespace MaschinenDataein.Helper
{
    /// <summary>
    /// Packungszähler und Maschinentakte sind Zählerstände der SPS, keine Mengen je Datensatz.
    /// Die Menge zwischen zwei Datensätzen ist die Differenz; wird der Zähler zurückgesetzt (neuer Wert kleiner),
    /// zählt der neue Stand als Menge seit dem Reset. Ohne Vorwert ist die Menge 0.
    /// </summary>
    public static class Zaehler
    {
        public static long Delta(int? vorher, int aktuell)
        {
            if (!vorher.HasValue) return 0;
            var neu = Math.Max(0, aktuell);
            var alt = Math.Max(0, vorher.Value);
            return neu >= alt ? (long)neu - alt : neu;
        }
    }
}
