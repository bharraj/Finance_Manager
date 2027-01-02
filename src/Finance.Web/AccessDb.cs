using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace Finance.Web;

public enum Access { Viewer, Editor, Owner }

public sealed class Person : IdentityUser
{
    public Guid? HomeId { get; set; }
    public Home? Home { get; set; }
    public Access Access { get; set; }
    public string? RecoveryHash { get; set; }
    public bool CanEdit => HomeId.HasValue && Access is Access.Editor or Access.Owner;
}

public sealed class Home
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public required string Name { get; set; }
}

public sealed class Invitation
{
    public required string Id { get; set; } // SHA-256 of the random invitation code
    public required Guid HomeId { get; set; }
    public Access Access { get; set; }
    public DateTime ExpiresUtc { get; set; } = DateTime.UtcNow.AddHours(24);
}

public sealed class AccessEvent
{
    public long Id { get; set; }
    public required Guid HomeId { get; set; }
    public DateTime AtUtc { get; set; } = DateTime.UtcNow;
    public required string Actor { get; set; }
    public required string Change { get; set; }
}

public sealed class AccessDb(DbContextOptions<AccessDb> options) : IdentityDbContext<Person>(options)
{
    public DbSet<Home> Homes => Set<Home>();
    public DbSet<Invitation> Invitations => Set<Invitation>();

    public DbSet<LedgerRecord> Ledger => Set<LedgerRecord>();
    public DbSet<AccessEvent> Events => Set<AccessEvent>();

    public void Record(Person actor, string change) => Events.Add(new AccessEvent
    {
        HomeId = actor.HomeId!.Value, Actor = actor.UserName!, Change = change
    });

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        var ledger = builder.Entity<LedgerRecord>();
        ledger.HasIndex(r => new { r.HomeId, r.AuthorId, r.SubmissionId }).IsUnique();
        ledger.HasIndex(r => new { r.HomeId, r.Date });
        ledger.HasOne<Home>().WithMany().HasForeignKey(r => r.HomeId).OnDelete(DeleteBehavior.Restrict);
        ledger.HasOne<Person>().WithMany().HasForeignKey(r => r.AuthorId).OnDelete(DeleteBehavior.Restrict);
        ledger.Property(r => r.Kind).HasConversion<string>();
        ledger.Property(r => r.Category).HasConversion<string>();
        ledger.ToTable("Ledger", table =>
        {
            table.HasCheckConstraint("CK_Ledger_Amount",
                "Cents BETWEEN 0 AND 99999999 AND (Kind = 'Budget' OR Cents > 0)");
            table.HasCheckConstraint("CK_Ledger_Kind",
                "(Kind = 'Contribution' AND Category IS NULL) OR (Kind IN ('Expense', 'Budget') AND Category IS NOT NULL)");
        });
        builder.Entity<AccessEvent>().HasIndex(e => new { e.HomeId, e.Id });
        builder.Entity<AccessEvent>().HasOne<Home>().WithMany().HasForeignKey(e => e.HomeId);
        builder.Entity<Invitation>().HasOne<Home>().WithMany().HasForeignKey(x => x.HomeId);
    }
}
