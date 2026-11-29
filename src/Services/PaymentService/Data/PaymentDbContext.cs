using Microsoft.EntityFrameworkCore;
using PaymentService.Models;

namespace PaymentService.Data;

public class PaymentDbContext : DbContext
{
    public PaymentDbContext(DbContextOptions<PaymentDbContext> options) : base(options)
    {
    }

    public DbSet<Payment> Payments => Set<Payment>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Payment>(entity =>
        {
            entity.HasKey(p => p.PaymentId);
            // 1:1 cross-service order reference
            entity.HasIndex(p => p.OrderId).IsUnique();
            entity.Property(p => p.OrderId).IsRequired();
            entity.Property(p => p.Amount).HasPrecision(10, 2).HasColumnType("decimal(10,2)");
            entity.Property(p => p.PaymentDate).HasColumnType("datetime").HasDefaultValueSql("GETUTCDATE()");
            entity.Property(p => p.PaymentMethod).IsRequired().HasMaxLength(20).HasColumnType("varchar(20)");
            entity.Property(p => p.PaymentStatus).IsRequired().HasMaxLength(20).HasColumnType("varchar(20)");
        });
    }
}
