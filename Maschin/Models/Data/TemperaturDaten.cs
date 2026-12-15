using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MaschinenDataein.Models.Data
{
    [Table("Temperaturdaten")]
    public class TemperaturDaten : IMaschinenDaten
    {
        [Key]
        [Column("Id")]
        public long Id { get; set; }

        [Column("Timestamp")]
        [Required]
        public DateTime Timestamp { get; set; }

        [Column("MaschinenId")]
        [Required]
        public long MaschinenId { get; set; }

        [ForeignKey("MaschinenId")]
        public virtual Maschine? Maschine { get; set; }

        [Column("PRnummer")]
        [Required]
        public int PRnummer { get; set; }

        [Column("Solltemp1")]
        [Required]
        public int Solltemp1 { get; set; }

        // ACHTUNG – Spalten Isstemp1/Isstemp2 sind in der Datenbank vertauscht befüllt (Softing-Zuordnung):
        // Spalte "Isstemp2" gehört zu Solltemp1 (Formwerkzeug), Spalte "Isstemp1" zu Solltemp2 (Siegelwerkzeug).
        // Beleg: Maschine-01 Soll 115/140 °C ↔ Ist 114,3/139,9 °C; Maschine-02 Soll 90/180 °C ↔ Ist 100,0/179,9 °C.
        // Formtemperaturen liegen typisch bei 90–120 °C, Siegeltemperaturen bei 140–180 °C.
        // Die Zuordnung wird hier korrigiert, damit alle Ansichten Soll und Ist desselben Werkzeugs vergleichen.
        [Column("Isstemp2")]
        [Required]
        public int Isstemp1 { get; set; }

        [Column("Solltemp2")]
        [Required]
        public int Solltemp2 { get; set; }

        [Column("Isstemp1")]
        [Required]
        public int Isstemp2 { get; set; }
    }
}