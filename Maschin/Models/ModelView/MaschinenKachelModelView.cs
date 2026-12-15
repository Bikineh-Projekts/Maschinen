namespace MaschinenDataein.Models.ModelView
{
    /// <summary>Zustand einer Maschine auf der Startseite – bestimmt Farbe und Symbol der Kachel.</summary>
    public enum KachelStatus
    {
        Gut,
        Warnung,
        Kritisch,
        Unbekannt
    }

    /// <summary>Eine Kachel der Startseite: das Wichtigste zu einer Maschine auf einen Blick.</summary>
    public class MaschinenKachel
    {
        public long MaschinenId { get; set; }
        public string Bezeichnung { get; set; } = "";

        public KachelStatus Status { get; set; } = KachelStatus.Unbekannt;
        public string StatusText { get; set; } = "Keine Daten";

        /// <summary>Zeitpunkt des neuesten Datensatzes dieser Maschine.</summary>
        public DateTime? Stand { get; set; }

        public string? Programm { get; set; }

        // Produktion am Tag des neuesten Datensatzes
        public DateTime? ProduktionsTag { get; set; }
        public long Packungen { get; set; }
        public long Takte { get; set; }

        /// <summary>Takte je Stunde (0–23) für den Verlauf in der Kachel.</summary>
        public long[] TakteProStunde { get; set; } = new long[24];

        /// <summary>Üblicher Tageswert (Median der letzten 30 Produktionstage) – Vergleich für die Packungen-Messuhr.</summary>
        public double? UeblichePackungen { get; set; }

        /// <summary>Summe der Soll-Mengen aus der Produktionsplanung für diesen Tag (falls geplant).</summary>
        public int? SollMenge { get; set; }

        public List<string> AktiveAlarme { get; set; } = new();

        public string? Zustand { get; set; }
        public DateTime? ZustandSeit { get; set; }

        public string? LetzteStoerung { get; set; }
        public DateTime? LetzteStoerungZeit { get; set; }

        public decimal? Ist1 { get; set; }
        public decimal? Soll1 { get; set; }
        public decimal? Ist2 { get; set; }
        public decimal? Soll2 { get; set; }

        /// <summary>Ab dieser Abweichung (Kelvin) gilt eine Temperatur als auffällig.</summary>
        public const decimal ToleranzWarnungK = 5m;
        /// <summary>Ab dieser Abweichung (Kelvin) gilt eine Temperatur als kritisch.</summary>
        public const decimal ToleranzKritischK = 15m;
        /// <summary>Ältere Daten gelten nicht mehr als aktuell.</summary>
        public const int VeraltetNachMinuten = 30;

        /// <summary>Neuester Datensatz ist älter als <see cref="VeraltetNachMinuten"/>.</summary>
        public bool Veraltet { get; set; }

        /// <summary>Ist minus Soll in Kelvin (Unterfolie / Oberfolie).</summary>
        public decimal? Abweichung1 => Ist1.HasValue && Soll1.HasValue ? Ist1.Value - Soll1.Value : null;
        public decimal? Abweichung2 => Ist2.HasValue && Soll2.HasValue ? Ist2.Value - Soll2.Value : null;

        public KachelStatus Stufe1 => Bewerte(Abweichung1);
        public KachelStatus Stufe2 => Bewerte(Abweichung2);

        public static KachelStatus Bewerte(decimal? abweichung)
        {
            if (abweichung is null) return KachelStatus.Unbekannt;
            var betrag = Math.Abs(abweichung.Value);
            if (betrag >= ToleranzKritischK) return KachelStatus.Kritisch;
            if (betrag >= ToleranzWarnungK) return KachelStatus.Warnung;
            return KachelStatus.Gut;
        }

        /// <summary>Anteil der Soll-Menge in Prozent (nur mit Planung).</summary>
        public int? SollProzent => SollMenge is > 0 ? (int)Math.Round(Packungen * 100.0 / SollMenge.Value) : null;
    }

    /// <summary>Ein Eintrag im Ereignisverlauf der Startseite (Alarm, Störung oder Zustandswechsel).</summary>
    public class Ereignis
    {
        public DateTime Zeit { get; set; }
        public string Maschine { get; set; } = "";
        public string Art { get; set; } = "";
        public string Text { get; set; } = "";
        public KachelStatus Stufe { get; set; }
    }
}
