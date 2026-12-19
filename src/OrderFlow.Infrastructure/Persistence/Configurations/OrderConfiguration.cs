using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OrderFlow.Domain.Aggregates;
using OrderFlow.Domain.ValueObjects;

namespace OrderFlow.Infrastructure.Persistence.Configurations;

public sealed class OrderConfiguration : IEntityTypeConfiguration<Order>
{
    public void Configure(EntityTypeBuilder<Order> builder)
    {
        builder.ToTable("Orders");

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id)
            .HasConversion(id => id.Value, value => OrderId.From(value))
            .ValueGeneratedNever();

        builder.Property(x => x.CustomerEmail)
            .HasConversion(email => email.Value, value => new Email(value))
            .HasMaxLength(320)
            .IsRequired();

        builder.Property(x => x.Currency)
            .HasMaxLength(3)
            .IsFixedLength()
            .IsRequired();

        builder.Property(x => x.Region)
            .HasMaxLength(16)
            .IsRequired();

        builder.Property(x => x.Status)
            .HasConversion<string>()
            .HasMaxLength(32)
            .IsRequired();

        builder.Property(x => x.RowVersion)
            .IsRowVersion();

        builder.Ignore(x => x.TotalAmount);

        builder.OwnsMany(x => x.Items, items =>
        {
            items.ToTable("OrderItems");
            items.Property<Guid>("Id").ValueGeneratedOnAdd();
            items.HasKey("Id");
            items.WithOwner().HasForeignKey("OrderId");

            items.Property(i => i.ProductId).IsRequired();
            items.Property(i => i.Quantity).IsRequired();

            items.OwnsOne(i => i.UnitPrice, money =>
            {
                money.Property(m => m.Amount)
                    .HasColumnName("UnitPriceAmount")
                    .HasPrecision(18, 2)
                    .IsRequired();

                money.Property(m => m.Currency)
                    .HasColumnName("UnitPriceCurrency")
                    .HasMaxLength(3)
                    .IsFixedLength()
                    .IsRequired();
            });

            items.Ignore(i => i.LineTotal);
        });

        builder.Navigation(x => x.Items)
            .UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.Ignore(x => x.DomainEvents);
    }
}