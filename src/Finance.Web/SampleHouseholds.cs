using Finance.Household;

namespace Finance.Web;

// Only sample financial activity is kept here. Never open a personal ledger from this project.
public sealed class SampleHouseholds
{
    private readonly Dictionary<Guid, HouseholdMonth[]> homes = [];

    // Same lifetime as the sample records. A reset must not let an old submission run again.
    private readonly HashSet<(Guid Home, string Actor, Guid Submission)> processed = [];

    private HouseholdMonth[] Months(Guid id)
    {
        if (!homes.TryGetValue(id, out var months)) homes[id] = months = DemoData.Create();
        return months;
    }

    public HouseholdMonth[] Read(Guid id)
    {
        lock (homes) return Months(id).Select(m => m.Snapshot()).ToArray();
    }

    public bool Change(Guid id, string actor, Guid submission, int index, Action<HouseholdMonth> change)
    {
        lock (homes)
        {
            var key = (id, actor, submission);
            if (processed.Contains(key)) return false;
            change(Months(id)[index]);
            processed.Add(key);
            return true;
        }
    }

    public void Reset(Guid id)
    {
        lock (homes) homes.Remove(id);
    }
}
