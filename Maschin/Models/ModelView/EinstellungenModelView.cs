using MaschinenDataein.Models.Data;

namespace MaschinenDataein.Models.ModelView
{
    /// <summary>Eine Maschine in der Übersicht der Einstellungen, mit dem Zeitpunkt der letzten Messdaten.</summary>
    public class MaschinenZeile
    {
        public Maschine Maschine { get; set; } = new();
        public DateTime? LetzteDaten { get; set; }
        public int Programme { get; set; }
    }

    public class EinstellungenModelView
    {
        /// <summary>true, wenn ein Passwort konfiguriert und in dieser Sitzung eingegeben wurde.</summary>
        public bool Freigeschaltet { get; set; }
        /// <summary>false, wenn in der Konfiguration kein Passwort hinterlegt ist – Bearbeiten ist dann gesperrt.</summary>
        public bool PasswortKonfiguriert { get; set; }

        public List<MaschinenZeile> Maschinen { get; set; } = new();

        /// <summary>Formular „Maschine“: neue Maschine (Id = 0 / unbekannt) oder Bearbeitung.</summary>
        public Maschine Formular { get; set; } = new();
        public bool FormularNeu { get; set; } = true;

        /// <summary>Maschine, deren Programme angezeigt werden.</summary>
        public long ProgrammMaschine { get; set; }
        public List<Programm> Programme { get; set; } = new();
        public Programm ProgrammFormular { get; set; } = new();
        public bool ProgrammNeu { get; set; } = true;
    }
}
