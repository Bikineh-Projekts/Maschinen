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

        public double Laufstunden => LaufSekunden / 3600.0;
        public double? PackungenProStunde => Laufstunden > 0.05 ? Packungen / Laufstunden : null;
        public double? TakteProMinute => LaufSekunden > 180 ? Takte / (LaufSekunden / 60.0) : null;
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

        public double? PackungenProStunde => Laufstunden > 0.05 ? Packungen / Laufstunden : null;
    }

    public class ProduktionModelView
    {
        public DateTime Von { get; set; }
        public DateTime Bis { get; set; }
        public List<ProduktionsLauf> Laeufe { get; set; } = new();
        public List<ProgrammLeistung> Programme { get; set; } = new();
        public List<ReihenfolgeVorschlag> Vorschlaege { get; set; } = new();
        public DateTime? LetzteDaten { get; set; }

        public bool HatDaten => Laeufe.Count > 0;
        public long Packungen => Laeufe.Sum(l => l.Packungen);
        public double Laufstunden => Laeufe.Sum(l => l.Laufstunden);
        public double? PackungenProStunde => Laufstunden > 0.05 ? Packungen / Laufstunden : null;
    }
}

namespace MaschinenDataein.Models.ModelView
{
    /// <summary>Ein Programm im Reihenfolge-Vorschlag.</summary>
    public class VorschlagSchritt
    {
        public string Programm { get; set; } = "";
        public double SiegelSoll { get; set; }
        public double? FormSoll { get; set; }
        /// <summary>true = Solltemperatur aus den Temperaturdaten, false = unter „Einstellungen“ hinterlegt.</summary>
        public bool Gemessen { get; set; }
        /// <summary>Durchschnittliche Laufzeit je Produktionstag (Stunden) – Länge des Blocks im Plan.</summary>
        public double DauerStunden { get; set; }
        public double StartStunde { get; set; }
        public double EndeStunde => StartStunde + DauerStunden;
    }

    /// <summary>
    /// Vorschlag für die Tagesreihenfolge einer Maschine: Programme nach Siegeltemperatur wie eine Glockenkurve –
    /// kühl beginnen, in der Mitte am heißesten, kühl enden. Dazu der Vergleich der Temperatursprünge je Tag.
    /// </summary>
    public class ReihenfolgeVorschlag
    {
        public const double SchichtBeginn = 6.0;

        public string Maschine { get; set; } = "";
        public List<VorschlagSchritt> Schritte { get; set; } = new();
        public double TempMin => Schritte.Count > 0 ? Schritte.Min(s => s.SiegelSoll) : 0;
        public double TempMax => Schritte.Count > 0 ? Schritte.Max(s => s.SiegelSoll) : 0;
        /// <summary>Ø Summe |ΔT| zwischen aufeinanderfolgenden Programmen je Tag – tatsächliche Reihenfolge.</summary>
        public double SpruengeIst { get; set; }
        /// <summary>Dasselbe, wenn jeder Tag in Glocken-Reihenfolge gefahren worden wäre.</summary>
        public double SpruengeVorschlag { get; set; }
        public bool HatAnnahmen => Schritte.Any(s => !s.Gemessen);

        private GaussAnpassung? _anpassung;
        /// <summary>Gauß-Kurve nach der Methode der kleinsten Quadrate (einmal berechnet).</summary>
        public GaussAnpassung Anpassung => _anpassung ??= GaussAnpassung.Berechnen(this);
    }

    /// <summary>
    /// Kleinste-Quadrate-Anpassung T(t) = B + A · e^(−(t − μ)² / 2σ²) an den Temperaturverlauf des Vorschlags
    /// (Treppenfunktion der Siegel-Sollwerte, alle 5 min abgetastet). Für jedes (μ, σ) im Raster werden A und B
    /// linear gelöst; gewählt wird das Paar mit der kleinsten Fehlerquadratsumme. R² = 1 − SQ_Rest / SQ_Gesamt
    /// sagt, wie gut der Plan einer Glocke folgt (1 = perfekt).
    /// </summary>
    public record GaussAnpassung(double B, double A, double Mu, double Sigma, double R2)
    {
        public double Wert(double t) => Sigma > 0 ? B + A * Math.Exp(-Math.Pow(t - Mu, 2) / (2 * Sigma * Sigma)) : B;

        public static GaussAnpassung Berechnen(ReihenfolgeVorschlag v)
        {
            if (v.Schritte.Count == 0) return new(0, 0, 0, 0, 0);
            var t0 = v.Schritte.First().StartStunde;
            var t1 = v.Schritte.Last().EndeStunde;
            var punkte = new List<(double T, double Y)>();
            for (var t = t0 + 1 / 24.0; t < t1; t += 1 / 12.0)
            {
                var s = v.Schritte.FirstOrDefault(x => t >= x.StartStunde && t < x.EndeStunde) ?? v.Schritte.Last();
                punkte.Add((t, s.SiegelSoll));
            }
            var mittel = punkte.Average(p => p.Y);
            var sqGesamt = punkte.Sum(p => Math.Pow(p.Y - mittel, 2));
            if (punkte.Count < 3 || sqGesamt < 1e-9) return new(mittel, 0, (t0 + t1) / 2, (t1 - t0) / 4, 0);

            var dauer = t1 - t0;
            GaussAnpassung? beste = null;
            var besteSq = double.MaxValue;
            for (var i = 0; i <= 60; i++)
            for (var j = 1; j <= 40; j++)
            {
                var mu = t0 + dauer * i / 60.0;
                var sigma = dauer * j / 80.0;
                // lineare Kleinste Quadrate für y = B + A·g
                double n = punkte.Count, sg = 0, sgg = 0, sy = 0, sgy = 0;
                foreach (var (t, y) in punkte)
                {
                    var g = Math.Exp(-Math.Pow(t - mu, 2) / (2 * sigma * sigma));
                    sg += g; sgg += g * g; sy += y; sgy += g * y;
                }
                var nenner = n * sgg - sg * sg;
                if (Math.Abs(nenner) < 1e-12) continue;
                var a = (n * sgy - sg * sy) / nenner;
                var b = (sy - a * sg) / n;
                var sq = punkte.Sum(p => Math.Pow(p.Y - (b + a * Math.Exp(-Math.Pow(p.T - mu, 2) / (2 * sigma * sigma))), 2));
                if (sq < besteSq) { besteSq = sq; beste = new(b, a, mu, sigma, 1 - sq / sqGesamt); }
            }
            return beste ?? new(mittel, 0, (t0 + t1) / 2, dauer / 4, 0);
        }
    }
}
