using Microsoft.EntityFrameworkCore;
using ModernCatalogApi.Data;
using ModernCatalogApi.Models;

namespace ModernCatalogApi.Services;

public static class CatalogSeeder
{
    public static readonly Product[] DefaultProducts =
    [
        new() { Sku = "AUR-1001", Name = "Cafeteira Expresso Aurora Inox", Category = "Eletroportáteis", Price = 499.90m, Stock = 24, Active = true },
        new() { Sku = "AUR-1002", Name = "Fone Bluetooth Noise Cancelling", Category = "Áudio", Price = 349.00m, Stock = 42, Active = true },
        new() { Sku = "AUR-1003", Name = "Teclado Mecânico Compacto ABNT2", Category = "Periféricos", Price = 279.50m, Stock = 18, Active = true },
        new() { Sku = "AUR-1004", Name = "Monitor Ultrawide 29 Polegadas", Category = "Monitores", Price = 1299.00m, Stock = 9, Active = true },
        new() { Sku = "AUR-1005", Name = "Mochila Executiva Impermeável", Category = "Acessórios", Price = 189.90m, Stock = 55, Active = true }
    ];

    public static async Task EnsureSeededAsync(CatalogDbContext db, CancellationToken ct = default)
    {
        if (db.Database.IsSqlServer())
        {
            await db.Database.EnsureCreatedAsync(ct);
        }

        if (await db.Products.AnyAsync(ct))
        {
            return;
        }

        db.Products.AddRange(DefaultProducts.Select(p => new Product
        {
            Sku = p.Sku,
            Name = p.Name,
            Category = p.Category,
            Price = p.Price,
            Stock = p.Stock,
            Active = p.Active,
            UpdatedAtUtc = DateTime.UtcNow
        }));

        await db.SaveChangesAsync(ct);
    }
}
