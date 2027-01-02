using Finance.Web;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

internal static class UpgradeChecks
{
    public static void Run(string directory)
    {
        var path = Path.Combine(directory, "legacy.db");
        using var db = new AccessDb(new DbContextOptionsBuilder<AccessDb>().UseSqlite($"Data Source={path}").Options);
        // Emulate the previous unversioned database, including an outstanding invitation.
        db.GetService<IMigrator>().Migrate(AccessSchema.Baseline);
        db.Database.ExecuteSqlRaw("DROP TABLE __EFMigrationsHistory");
        var home = Guid.NewGuid();
        var code = Codes.New();
        db.Database.ExecuteSqlInterpolated($"INSERT INTO Homes VALUES ({home}, 'Test home')");
        db.Database.ExecuteSqlInterpolated($"""
            INSERT INTO AspNetUsers
            (Id, UserName, HomeId, Access, EmailConfirmed, PhoneNumberConfirmed, TwoFactorEnabled, LockoutEnabled, AccessFailedCount)
            VALUES ('one','First',{home},2,0,0,0,1,0), ('two','Second',{home},0,0,0,0,1,0)
            """);
        db.Database.ExecuteSqlInterpolated($"INSERT INTO Invitations VALUES ({code}, {home}, 0, {DateTime.UtcNow.AddHours(1)})");
        AccessSchema.Upgrade(db);
        AccessSchema.Upgrade(db);
        if (db.Users.Count(p => p.HomeId == home) != 2 || db.Users.Single(p => p.Id == "one").Access != Access.Owner ||
            db.Users.Single(p => p.Id == "two").Access != Access.Viewer ||
            db.Invitations.Single().Id != Codes.Hash(code) || db.Database.GetPendingMigrations().Any() ||
            Directory.GetFiles(directory, "legacy.db.phase2-*.db").Length != 1)
            throw new InvalidOperationException("Upgrade failed to preserve Phase 2 data.");
        Console.WriteLine("PASS: legacy backup, account roles, invite conversion and repeat startup");

        var existing = Path.Combine(directory, "existing.db");
        using var phase25 = new AccessDb(new DbContextOptionsBuilder<AccessDb>().UseSqlite($"Data Source={existing}").Options);
        phase25.GetService<IMigrator>().Migrate("20270102004345_HouseholdAdministration");
        phase25.Homes.Add(new Home { Id = home, Name = "Existing household" });
        phase25.Events.Add(new AccessEvent { HomeId = home, Actor = "First", Change = "Created the household" });
        phase25.SaveChanges();
        phase25.ChangeTracker.Clear();
        AccessSchema.Upgrade(phase25);
        AccessSchema.Upgrade(phase25);
        if (phase25.Ledger.Any() || phase25.Events.Single().HomeId != home ||
            Directory.GetFiles(directory, "existing.db.before-upgrade-*.db").Length != 1)
            throw new InvalidOperationException("Phase 2.5 upgrade altered access history or populated sample records.");
        Console.WriteLine("PASS: Phase 2.5 migration backs up once and starts with an empty ledger");
    }
}
