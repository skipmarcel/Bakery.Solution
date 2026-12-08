using Bakery.Core.Orders;
using Bakery.Core.Products;
using Bakery.Infrastructure.Pim;
using Microsoft.EntityFrameworkCore;

namespace Bakery.Infrastructure.Data;

/// <summary>
/// The EF Core "unit of work": each DbSet maps to a table. Querying a DbSet
/// becomes SQL, and SaveChangesAsync() writes tracked changes back in one transaction.
/// </summary>
public class BakeryDbContext(DbContextOptions<BakeryDbContext> options) : DbContext(options)
{
    public DbSet<Product> Products => Set<Product>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<SyncRun> SyncRuns => Set<SyncRun>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // Picks up every IEntityTypeConfiguration<T> class in this project.
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(BakeryDbContext).Assembly);
    }
}
