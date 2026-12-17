using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using QuickBite.Order.Domain.Enums;
using QuickBite.Order.Domain.Orders.AggregateRoots;
using Volo.Abp.EntityFrameworkCore.Modeling;

public class OrderConfiguration :
    IEntityTypeConfiguration<Order>
{
    public void Configure(
        EntityTypeBuilder<Order> builder)
    {
        builder.ToTable("Orders");

        builder.ConfigureByConvention();

        builder.Property(x => x.OrderCode)
            .IsRequired()
            .HasMaxLength(24);

        builder.HasIndex(x => x.OrderCode)
            .IsUnique();

        builder.Property(x => x.Currency)
            .HasMaxLength(8);

        builder.Property(x => x.TotalAmount)
            .HasPrecision(14, 2);

        builder.Property(x => x.PaymentMethod)
            .HasConversion<string>()
            .HasMaxLength(32)
            .HasDefaultValue(PaymentMethod.MockPayment)
            .IsRequired();

        builder.Property(x => x.PaymentTransactionId)
            .HasMaxLength(128);

        builder.Property(x => x.PaymentRefundStatus)
            .HasMaxLength(32);

        builder.Property(x => x.RefundFailureReason)
            .HasMaxLength(500);

        builder.Property(x => x.QuickSignDocumentId)
            .HasMaxLength(64);

        builder.Property(x => x.QuickSignDocumentCode)
            .HasMaxLength(64);

        builder.HasIndex(x => x.QuickSignDocumentCode);

        builder.HasIndex(x => x.CustomerId);

        builder.HasIndex(x => x.RestaurantId);

        builder.OwnsOne(
            x => x.DeliveryAddress,
            address =>
            {
                address.Property(x => x.FullName);

                address.Property(x => x.PhoneNumber);

                address.Property(x => x.AddressLine);

                address.Property(x => x.Ward);

                address.Property(x => x.District);

                address.Property(x => x.Province);

                address.Property(x => x.Note);

                address.Property(x => x.Latitude);

                address.Property(x => x.Longitude);
            });
    }
}