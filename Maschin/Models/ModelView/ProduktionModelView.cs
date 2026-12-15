namespace MaschinenDataein.Models.ModelView
{
    /// <summary>
    /// Ein Produktionslauf: eine Maschine fährt ein Programm ohne Unterbrechung über 30 Minuten.
    /// Ein neuer Lauf beginnt bei Programmwechsel, neuem Tag oder längerer Pause.
    /// </summary>
    public class ProduktionsLauf
    {
        /// <summary>Pause, ab der ein neuer Lauf beginnt (Minuten).</summary>
        public const double NeuerLaufNachMinuten = 30;

        public long MaschinenId { get; set; }
        public string Maschine { get; set; } = "";
        public string Programm { get; set; } = "";
        public DateTime Start { get; set; }
        public DateTime Ende { get; set; }

        /// <summary>Reine Laufzeit: Zeit zwischen Takten, Lücken über 10 Min. zählen nicht.</summary>
        public double LaufSekunden { get; set; }
        public long Takte { get; set; }
        public long Packungen { get; set; }

        // Temperatur im Lauf (gemessen)
        public int Messwerte { get; set; }
        public double SummeIst1 { get; set; }
        public double SummeIst2 { get; set; }
        public double SummeQuadrat1 { get; set; }
        public double SummeQuadrat2 { get; set; }
        public double SummeAbw1 { get; set; }
        public double SummeAbw2 { get; set; }

        /// <summary>Mittlere Ist-Temperaturen der Maschine – Ersatz ohne Messung im Lauf.</summary>
        public double? ErsatzIst1 { get; set; }
        public double? ErsatzIst2 { get; set; }

        public bool HatTemperatur => Messwerte > 0;
        public double Laufstunden => LaufSekunden / 3600.0;
        public double? PackungenProStunde => Laufstunden > 0.05 ? Packungen / Laufstunden : null;
        public double? TakteProMinute => LaufSekunden > 180 ? Takte / (LaufSekunden / 60.0) : null;

        public double? EnergieIst1 => HatTemperatur ? SummeIst1 / Messwerte : ErsatzIst1;
        public double? EnergieIst2 => HatTemperatur ? SummeIst2 / Messwerte : ErsatzIst2;
        public bool TemperaturGeschaetzt => !HatTemperatur && ErsatzIst1.HasValue;

        /// <summary>Heizenergie beider Werkzeuge im Lauf (kJ) – Rechenweg wie auf der Seite Energie.</summary>
        public double? HeizenergieKj => EnergieIst1 is double t1 && EnergieIst2 is double t2
            ? (EnergieAnnahmen.Heizleistung(EnergieAnnahmen.HeizleistungFormKw, t1)
             + EnergieAnnahmen.Heizleistung(EnergieAnnahmen.HeizleistungSiegelKw, t2)) * LaufSekunden
            : null;
        public double? KjJePackung => HeizenergieKj is double e && Packungen > 0 && e > 0 ? e / Packungen : null;

        /// <summary>Mittlere quadratische Abweichung Ist − Soll (K²) je Werkzeug.</summary>
        public double? Mse1 => HatTemperatur ? SummeQuadrat1 / Messwerte : null;
        public double? Mse2 => HatTemperatur ? SummeQuadrat2 / Messwerte : null;
        /// <summary>Wurzel aus dem MSE beider Werkzeuge (K) – typische Abweichung.</summary>
        public double? Rmse => HatTemperatur ? Math.Sqrt((SummeQuadrat1 + SummeQuadrat2) / (2.0 * Messwerte)) : null;
        /// <summary>Mittlere Abweichung mit Vorzeichen (K): positiv = zu warm.</summary>
        public double? Bias1 => HatTemperatur ? SummeAbw1 / Messwerte : null;
        public double? Bias2 => HatTemperatur ? SummeAbw2 / Messwerte : null;
    }

    /// <summary>Alle Läufe eines Programms im Zeitraum zusammengefasst.</summary>
    public class ProgrammLeistung
    {
        public string Maschine { get; set; } = "";
        public string Programm { get; set; } = "";
        public int Laeufe { get; set; }
        public int Tage { get; set; }
        public DateTime ErsterStart { get; set; }
        public DateTime LetztesEnde { get; set; }
        public double Laufstunden { get; set; }
        public long Takte { get; set; }
        public long Packungen { get; set; }
        public double HeizenergieKj { get; set; }
        public bool EnergieGeschaetzt { get; set; }
        public int Messwerte { get; set; }
        public double SummeQuadrat1 { get; set; }
        public double SummeQuadrat2 { get; set; }

        public double? PackungenProStunde => Laufstunden > 0.05 ? Packungen / Laufstunden : null;
        public double? KjJePackung => Packungen > 0 && HeizenergieKj > 0 ? HeizenergieKj / Packungen : null;
        public double? Mse1 => Messwerte > 0 ? SummeQuadrat1 / Messwerte : null;
        public double? Mse2 => Messwerte > 0 ? SummeQuadrat2 / Messwerte : null;
        public double? Rmse => Messwerte > 0 ? Math.Sqrt((SummeQuadrat1 + SummeQuadrat2) / (2.0 * Messwerte)) : null;
    }

    public class ProduktionModelView
    {
        public DateTime Von { get; set; }
        public DateTime Bis { get; set; }
        public List<ProduktionsLauf> Laeufe { get; set; } = new();
        public List<ProgrammLeistung> Programme { get; set; } = new();
        public DateTime? LetzteDaten { get; set; }

        public bool HatDaten => Laeufe.Count > 0;
        public long Packungen => Laeufe.Sum(l => l.Packungen);
        public double Laufstunden => Laeufe.Sum(l => l.Laufstunden);
        public double HeizenergieKj => Laeufe.Sum(l => l.HeizenergieKj ?? 0);
        public double? PackungenProStunde => Laufstunden > 0.05 ? Packungen / Laufstunden : null;
        public double? KjJePackung => Packungen > 0 && HeizenergieKj > 0 ? HeizenergieKj / Packungen : null;
        public double? Rmse
        {
            get
            {
                var n = Laeufe.Sum(l => l.Messwerte);
                return n > 0 ? Math.Sqrt(Laeufe.Sum(l => l.SummeQuadrat1 + l.SummeQuadrat2) / (2.0 * n)) : null;
            }
        }
    }
}
