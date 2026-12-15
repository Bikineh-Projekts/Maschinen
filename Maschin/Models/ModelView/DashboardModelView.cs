namespace MaschinenDataein.Models.ModelView
{
    /// <summary>Startseite: Maschinen-Kacheln und gemeinsamer Ereignisverlauf.</summary>
    public class DashboardModelView
    {
        public List<MaschinenKachel> Kacheln { get; set; } = new();
        public List<Ereignis> Ereignisse { get; set; } = new();
    }
}
