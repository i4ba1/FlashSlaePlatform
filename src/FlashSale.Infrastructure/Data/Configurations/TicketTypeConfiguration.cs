using FlashSale.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FlashSale.Infrastructure.Data.Configurations;

public class TicketTypeConfiguration : IEntityTypeConfiguration<TicketType>
{
    public void Configure(EntityTypeBuilder<TicketType> builder)
    {
        builder.HasKey(t => t.Id);
        builder.Property(t => t.Id).HasDefaultValueSql("NEWSEQUENTIALID()");
        builder.Property(t => t.Name).HasMaxLength(100).IsRequired();
        builder.Property(t => t.Price).HasPrecision(18, 2);
        builder.Property(t => t.RowVersion).IsRowVersion();

        builder.HasIndex(t => t.EventId);

        builder.HasMany(t => t.Orders)
            .WithOne(o => o.TicketType)
            .HasForeignKey(o => o.TicketTypeId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
