using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using STO.Data.Context;

namespace STO.Tests;

public sealed class SqliteDb : IAsyncDisposable
{
    private readonly SqliteConnection _connection;

    public StoDbContext Db { get; }

    public SqliteDb()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();
        var options = new DbContextOptionsBuilder<StoDbContext>()
            .UseSqlite(_connection)
            .Options;
        Db = new StoDbContext(options);
        Db.Database.EnsureCreated();
    }

    public async ValueTask DisposeAsync()
    {
        await Db.DisposeAsync();
        await _connection.DisposeAsync();
    }
}
