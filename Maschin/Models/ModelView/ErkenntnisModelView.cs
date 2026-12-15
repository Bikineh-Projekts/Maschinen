namespace MaschinenDataein.Models.ModelView
{
    /// <summary>Ampel einer Erkenntnis: gut = passt, mittel = beobachten, schlecht = handeln, info = nur zur Orientierung.</summary>
    public enum ErkenntnisStufe { Info, Gut, Mittel, Schlecht }

    /// <summary>
    /// Eine Aussage in Alltagssprache für Nicht-Fachleute: Was ist los (Titel), woran sieht man es (Text),
    /// was ist zu tun (Tun). Die Rechnung dahinter steht weiter unten auf der Seite.
    /// </summary>
    public class Erkenntnis
    {
        public ErkenntnisStufe Stufe { get; set; } = ErkenntnisStufe.Info;
        /// <summary>Große Zahl links (optional), z. B. „97 %“.</summary>
        public string? Zahl { get; set; }
        public string? ZahlText { get; set; }
        public string Titel { get; set; } = "";
        public string Text { get; set; } = "";
        public string? Tun { get; set; }

        public string Klasse => Stufe.ToString().ToLowerInvariant();
        public string Icon => Stufe switch
        {
            ErkenntnisStufe.Gut => "bi-check-circle-fill",
            ErkenntnisStufe.Mittel => "bi-exclamation-triangle-fill",
            ErkenntnisStufe.Schlecht => "bi-x-octagon-fill",
            _ => "bi-info-circle-fill"
        };
    }
}
