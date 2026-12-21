using Microsoft.EntityFrameworkCore;
using OrderService.Models;

namespace OrderService.Data;

public class OrderDbContext : DbContext
{
    public OrderDbContext(DbContextOptions<OrderDbContext> options) : base(options)
    {
    }

    public DbSet<Order> Orders => Set<Order>();
    public DbSet<OrderItem> OrderItems => Set<OrderItem>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // Order configuration (includes active Cart rows where OrderStatus = 'Cart')
        modelBuilder.Entity<Order>(entity =>
        {
            entity.HasKey(o => o.OrderId);
            entity.HasIndex(o => o.DoctorID)
                  .IsUnique()
                  .HasFilter("[OrderStatus] = 'Cart'");
            entity.Property(o => o.DoctorID).IsRequired();
            entity.Property(o => o.TotalAmount).HasPrecision(18, 2);
            entity.Property(o => o.OrderStatus).IsRequired().HasMaxLength(20);
            entity.Property(o => o.PaymentStatus).IsRequired().HasMaxLength(20);
            entity.Property(o => o.StockRestored).HasDefaultValue(false);
            entity.Property(o => o.OrderDate).HasDefaultValueSql("GETUTCDATE()");

            // Order to OrderItem has (1:M)
            entity.HasMany(o => o.OrderItems)
                  .WithOne(oi => oi.Order)
                  .HasForeignKey(oi => oi.OrderId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        // OrderItem configuration
        modelBuilder.Entity<OrderItem>(entity =>
        {
            entity.HasKey(oi => oi.OrderItemId);
            entity.HasIndex(oi => new { oi.OrderId, oi.DrugId }).IsUnique();
            entity.Property(oi => oi.DrugName).IsRequired().HasMaxLength(150);
            entity.Property(oi => oi.UnitPrice).HasPrecision(18, 2);
            entity.Property(oi => oi.UnitCost).HasPrecision(18, 2);
            entity.Property(oi => oi.TotalCost).HasPrecision(18, 2);
            entity.Property(oi => oi.Quantity).IsRequired();
            entity.Property(oi => oi.DrugId).IsRequired();
        });
    }
}
