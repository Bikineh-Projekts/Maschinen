using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MaschinenDataein.Models.Data
{
    /// <summary>
    /// Programmnummer der Steuerung → Name, je Maschine. Optional die üblichen Solltemperaturen (°C),
    /// falls im gewählten Zeitraum keine Temperaturdaten vorliegen.
    /// </summary>
    [Table("programme")]
    public class Programm
    {
        [Column("MaschinenId")]
        public long MaschinenId { get; set; }

        [Column("PRnummer")]
        public int PRnummer { get; set; }

        [Required]
        [Column("Name")]
        [StringLength(100)]
        public string Name { get; set; } = string.Empty;

        [Column("SollForm")]
        public decimal? SollForm { get; set; }

        [Column("SollSiegel")]
        public decimal? SollSiegel { get; set; }
    }
}
