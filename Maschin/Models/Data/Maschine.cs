using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MaschinenDataein.Models.Data
{
    /// <summary>
    /// Eine Verpackungsmaschine. Die Id ist dieselbe MaschinenId, mit der die OPC-Anbindung die Messdaten schreibt.
    /// Neue Maschinen werden unter „Einstellungen“ angelegt.
    /// </summary>
    [Table("maschinen")]
    public class Maschine
    {
        [Key]
        [DatabaseGenerated(DatabaseGeneratedOption.None)]
        [Column("Id")]
        public long Id { get; set; }

        [Required]
        [Column("Bezeichnung")]
        [StringLength(200)]
        public string Bezeichnung { get; set; } = string.Empty;

        /// <summary>IP-Adresse der Steuerung (Information für die OPC-Anbindung).</summary>
        [Column("IpAdresse")]
        [StringLength(50)]
        public string? IpAdresse { get; set; }

        /// <summary>Nur aktive Maschinen erscheinen in Übersicht, Filtern und Auswertungen.</summary>
        [Column("Aktiv")]
        public bool Aktiv { get; set; } = true;
    }
}
