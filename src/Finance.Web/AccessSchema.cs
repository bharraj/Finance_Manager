using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Finance.Web;

public static class AccessSchema
{
    public const string Baseline = "20270102004303_PhaseTwoAccess";

    public static void Upgrade(AccessDb db)
    {
        db.Database.OpenConnection();
        try
        {
            var connection = (SqliteConnection)db.Database.GetDbConnection();
            if (!db.Database.GetAppliedMigrations().Any())
            {
                if (Schema(connection).Length != 0) AdoptLegacy(db, connection);
            }
            else if (db.Database.GetPendingMigrations().Any())
                Backup(connection, "before-upgrade");

            db.Database.Migrate();
        }
        finally { db.Database.CloseConnection(); }
    }

    private static string[] Schema(SqliteConnection connection)
    {
        using var query = connection.CreateCommand();
        query.CommandText = """
            SELECT sql FROM sqlite_schema
            WHERE sql IS NOT NULL AND name NOT GLOB 'sqlite_*' AND name NOT GLOB '__EF*'
            ORDER BY name
            """;
        using var reader = query.ExecuteReader();
        var definitions = new List<string>();
        while (reader.Read())
            definitions.Add(string.Concat(reader.GetString(0).Where(c => !char.IsWhiteSpace(c))));
        return definitions.ToArray();
    }

    // Phase 2 used EnsureCreated. Only mark an exact match as already migrated.
    private static void AdoptLegacy(AccessDb db, SqliteConnection source)
    {
        using var reference = new DesignAccessDb().CreateDbContext([]);
        reference.Database.OpenConnection();
        reference.GetService<IMigrator>().Migrate(Baseline);
        if (!Schema(source).SequenceEqual(Schema((SqliteConnection)reference.Database.GetDbConnection())))
            throw new InvalidOperationException("Unrecognized access database. Check the schema before upgrading.");

        Backup(source, "phase2");
        using var transaction = db.Database.BeginTransaction();
        source.CreateFunction<string, string>("invite_hash", Codes.Hash);
        db.Database.ExecuteSqlRaw("UPDATE Invitations SET Id = invite_hash(Id)");
        var history = db.GetService<IHistoryRepository>();
        db.Database.ExecuteSqlRaw(history.GetCreateIfNotExistsScript());
        db.Database.ExecuteSqlRaw(history.GetInsertScript(new HistoryRow(Baseline, ProductInfo.GetVersion())));
        transaction.Commit();
    }

    private static void Backup(SqliteConnection source, string label)
    {
        var backup = new SqliteConnectionStringBuilder
        {
            DataSource = source.DataSource + $".{label}-{Guid.NewGuid():N}.db", Pooling = false
        };
        using var destination = new SqliteConnection(backup.ToString());
        destination.Open();
        source.BackupDatabase(destination);
    }
}
