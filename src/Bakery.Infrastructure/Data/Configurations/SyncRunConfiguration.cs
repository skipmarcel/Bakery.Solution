using Bakery.Infrastructure.Pim;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Bakery.Infrastructure.Data.Configurations;

public class SyncRunConfiguration : IEntityTypeConfiguration<SyncRun>
{
    public void Configure(EntityTypeBuilder<SyncRun> builder)
    {
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Status).HasConversion<string>().HasMaxLength(20); // store "Succeeded", not 1
        builder.Property(r => r.Error).HasMaxLength(2000);
        // Issues is a List<string>; EF Core stores primitive collections as a JSON column automatically.
        builder.HasIndex(r => r.Status);
    }
}
