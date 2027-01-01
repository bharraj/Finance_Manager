using Finance.Household;
using static Finance.Household.Category;
using static Finance.Household.Member;

namespace Finance.Web;

internal static class DemoData
{
    internal static HouseholdMonth[] Create() =>
    [
        Month(9, 228000, 195000, 24500, 10850, 8500),
        Month(10, 242000, 198000, 27900, 11720, 9700),
        Month(11, 245000, 205000, 23640, 14380, 12600)
    ];

    private static HouseholdMonth Month(int month, long alex, long sam, long groceries, long hydro, long leisure)
    {
        var m = new HouseholdMonth(new DateOnly(2026, month, 1));
        m.SetLimit(Housing, 200000);
        m.SetLimit(Groceries, 65000);
        m.SetLimit(Utilities, 30000);
        m.SetLimit(Transport, 25000);
        m.SetLimit(Leisure, 20000);
        void Add(int day, long cents, Member who, Category? category = null) =>
            m.Add(new Entry(m.Start.AddDays(day - 1), cents, who, category));
        Add(1, alex, Alex);
        Add(1, sam, Sam);
        Add(2, 185000, Alex, Housing);
        Add(4, groceries, Sam, Groceries);
        Add(6, 8700, Alex, Transport);
        Add(9, 8020, Sam, Utilities);
        Add(11, 15200, Alex, Groceries);
        Add(15, leisure, Sam, Leisure);
        Add(18, hydro, Alex, Utilities);
        Add(21, 7680, Sam, Transport);
        Add(24, 11740, Sam, Groceries);
        return m;
    }
}
