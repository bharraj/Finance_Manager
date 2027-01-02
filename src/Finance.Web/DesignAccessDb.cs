using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Finance.Web;

// Scaffolding must never open the user's access database.
public sealed class DesignAccessDb : IDesignTimeDbContextFactory<AccessDb>
{
    public AccessDb CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<AccessDb>().UseSqlite("Data Source=:memory:").Options);
}
