using DotNet.Testcontainers.Configurations;
using Microsoft.EntityFrameworkCore;
using SubscriptionBilling.Tests;
using Testcontainers.MsSql;

[assembly: AssemblyFixture(typeof(SqlServerFixture))]

namespace SubscriptionBilling.Tests;

/// <summary>One real SQL Server in Docker, with one database, for all the tests.</summary>
public sealed class SqlServerFixture : IAsyncLifetime
{
    private readonly MsSqlContainer _container;

    public SqlServerFixture()
    {
        // The fixture removes its own container, so the extra cleanup image is not needed.
        TestcontainersSettings.ResourceReaperEnabled = false;
        _container = new MsSqlBuilder("mcr.microsoft.com/mssql/server:2025-latest").Build();
    }

    public BillingDbContext NewDbContext() => new(new DbContextOptionsBuilder<BillingDbContext>()
        .UseSqlServer(_container.GetConnectionString().Replace("Database=master", "Database=Billing"))
        .Options);

    public async ValueTask InitializeAsync()
    {
        await _container.StartAsync();
        await using var db = NewDbContext();
        await db.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => _container.DisposeAsync();
}
