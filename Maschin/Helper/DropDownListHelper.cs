using MaschinenDataein.Models;
using MaschinenDataein.Models.Data;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace MaschinenDataein.Helper
{
    public static class DropDownListHelper
    {
        /// <summary>Alle aktiven Maschinen (Einstellungen → „Aktiv“), nach Id sortiert.</summary>
        public static List<Maschine> GetAktiveMaschinen(MaschinenDbContext context)
            => context.Maschinen.AsNoTracking().Where(m => m.Aktiv).OrderBy(m => m.Id).ToList();

        /// <summary>Auswahlliste der aktiven Maschinen, auf Wunsch vorn „Alle Maschinen“ (Wert 0).</summary>
        public static List<SelectListItem> GetMaschinen(MaschinenDbContext context, bool mitAlle)
        {
            var items = GetAktiveMaschinen(context)
                .Select(m => new SelectListItem { Value = m.Id.ToString(), Text = m.Bezeichnung })
                .ToList();
            if (mitAlle) items.Insert(0, new SelectListItem { Value = "0", Text = "-- Alle Maschinen --" });
            return items;
        }
    }
}
