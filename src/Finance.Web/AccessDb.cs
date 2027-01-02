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

    public DbSet<AccessEvent> Events => Set<AccessEvent>();

    public void Record(Person actor, string change) => Events.Add(new AccessEvent
    {
        HomeId = actor.HomeId!.Value, Actor = actor.UserName!, Change = change
    });

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.Entity<AccessEvent>().HasIndex(e => new { e.HomeId, e.Id });
        builder.Entity<AccessEvent>().HasOne<Home>().WithMany().HasForeignKey(e => e.HomeId);
        builder.Entity<Invitation>().HasOne<Home>().WithMany().HasForeignKey(x => x.HomeId);
    }
}
