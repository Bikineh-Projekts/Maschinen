using MaschinenDataein.Models;
using Microsoft.EntityFrameworkCore;

namespace MaschinenDataein.Helper
{
    /// <summary>
    /// Programmnamen und übliche Solltemperaturen je Maschine aus der Tabelle „programme“.
    /// Wird beim Start und nach jeder Änderung unter „Einstellungen“ neu geladen und im Speicher gehalten,
    /// weil sehr viele Zeilen pro Seite einen Namen brauchen.
    /// </summary>
    public static class ProgrammnamenHelper
    {
        private sealed record Eintrag(string Name, double? SollForm, double? SollSiegel);

        private static Dictionary<(long MaschinenId, int PRnummer), Eintrag> _programme = new();

        public static void Laden(MaschinenDbContext db)
        {
            _programme = db.Programme.AsNoTracking()
                .ToList()
                .ToDictionary(p => (p.MaschinenId, p.PRnummer),
                              p => new Eintrag(p.Name.Trim(), (double?)p.SollForm, (double?)p.SollSiegel));
        }

        /// <summary>Name des Programms; leer, wenn die Nummer unbekannt ist.</summary>
        public static string GetName(long maschinenId, int prnummer)
            => _programme.TryGetValue((maschinenId, prnummer), out var e) ? e.Name : string.Empty;

        /// <summary>Name des Programms oder „Programm 12“, wenn die Nummer unbekannt ist.</summary>
        public static string NameOderNummer(long maschinenId, int prnummer)
        {
            var name = GetName(maschinenId, prnummer);
            return string.IsNullOrWhiteSpace(name) ? $"Programm {prnummer}" : name;
        }

        /// <summary>
        /// Alle bekannten Programmnamen der angegebenen Maschinen, alphabetisch –
        /// je Name die Maschinen, auf denen er vorkommt. Für den Programmfilter.
        /// </summary>
        public static List<(string Name, List<long> Maschinen)> NamenFuer(IEnumerable<long> maschinenIds)
        {
            var ids = maschinenIds.ToHashSet();
            return _programme
                .Where(e => ids.Contains(e.Key.MaschinenId) && !string.IsNullOrWhiteSpace(e.Value.Name))
                .GroupBy(e => e.Value.Name)
                .Select(g => (Name: g.Key, Maschinen: g.Select(e => e.Key.MaschinenId).Distinct().OrderBy(id => id).ToList()))
                .OrderBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
        }

        /// <summary>Hinterlegte Solltemperaturen (Form, Siegel) eines Programms auf einer Maschine.</summary>
        public static (double Form, double Siegel)? Solltemperaturen(long maschinenId, string programm)
        {
            var e = _programme
                .Where(x => x.Key.MaschinenId == maschinenId && x.Value.Name.Equals(programm.Trim(), StringComparison.OrdinalIgnoreCase))
                .Select(x => x.Value)
                .FirstOrDefault(x => x.SollForm.HasValue && x.SollSiegel.HasValue);
            return e != null ? (e.SollForm!.Value, e.SollSiegel!.Value) : null;
        }
    }
}
