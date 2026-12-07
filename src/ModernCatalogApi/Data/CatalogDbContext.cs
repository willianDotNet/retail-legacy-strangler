using Microsoft.EntityFrameworkCore;
using ModernCatalogApi.Models;

namespace ModernCatalogApi.Data;

public sealed class CatalogDbContext(DbContextOptions<CatalogDbContext> options) : DbContext(options)
{
    public DbSet<Product> Products => Set<Product>();
    public DbSet<Order> Orders => Set<Order>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Product>(entity =>
        {
            entity.HasKey(p => p.Id);
            entity.HasIndex(p => p.Sku).IsUnique();
            entity.Property(p => p.Sku).HasMaxLength(32).IsRequired();
            entity.Property(p => p.Name).HasMaxLength(200).IsRequired();
            entity.Property(p => p.Category).HasMaxLength(100).IsRequired();
            entity.Property(p => p.Price).HasPrecision(18, 2);
        });

        modelBuilder.Entity<Order>(entity =>
        {
            entity.HasKey(o => o.Id);
            entity.HasIndex(o => o.OrderId).IsUnique();
            entity.Property(o => o.OrderId).HasMaxLength(32).IsRequired();
            entity.Property(o => o.Sku).HasMaxLength(32).IsRequired();
            entity.Property(o => o.CustomerName).HasMaxLength(150).IsRequired();
            entity.Property(o => o.UnitPrice).HasPrecision(18, 2);
            entity.Property(o => o.TotalAmount).HasPrecision(18, 2);
        });
    }
}
