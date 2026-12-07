using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.ServiceModel;
using Aurora.LegacyRetail.Contracts;

namespace Aurora.LegacyRetail.Services
{
    [ServiceBehavior(InstanceContextMode = InstanceContextMode.Single)]
    public class LegacyCatalogService : ILegacyCatalogService
    {
        private readonly ConcurrentDictionary<string, LegacyProductDto> _products =
            new ConcurrentDictionary<string, LegacyProductDto>(StringComparer.OrdinalIgnoreCase);

        public LegacyCatalogService()
        {
            Seed();
        }

        public List<LegacyProductDto> GetProducts()
        {
            return _products.Values.OrderBy(p => p.Sku).ToList();
        }

        public LegacyProductDto GetProductBySku(string sku)
        {
            return _products.TryGetValue(sku, out var product) ? product : null;
        }

        public LegacyProductDto UpdateProductPrice(string sku, decimal newPrice)
        {
            if (newPrice <= 0) throw new FaultException("Price must be positive.");
            if (!_products.TryGetValue(sku, out var product))
                throw new FaultException($"SKU '{sku}' not found in legacy catalog.");

            product.Price = newPrice;
            return product;
        }

        public LegacyOrderResultDto CreateOrder(string sku, int quantity, string customerName)
        {
            if (quantity <= 0) throw new FaultException("Quantity must be positive.");
            if (!_products.TryGetValue(sku, out var product))
                throw new FaultException($"SKU '{sku}' not found.");
            if (product.Stock < quantity)
                throw new FaultException("Insufficient legacy stock.");

            product.Stock -= quantity;
            return new LegacyOrderResultDto
            {
                OrderId = "LEG-" + Guid.NewGuid().ToString("N").Substring(0, 8).ToUpperInvariant(),
                Sku = product.Sku,
                Quantity = quantity,
                TotalAmount = product.Price * quantity,
                CreatedAtUtc = DateTime.UtcNow
            };
        }

        private void Seed()
        {
            var initial = new[]
            {
                new LegacyProductDto { Sku = "AUR-1001", Name = "Cafeteira Expresso Aurora Inox", Category = "Eletroportáteis", Price = 499.90m, Stock = 24, Active = true },
                new LegacyProductDto { Sku = "AUR-1002", Name = "Fone Bluetooth Noise Cancelling", Category = "Áudio", Price = 349.00m, Stock = 42, Active = true },
                new LegacyProductDto { Sku = "AUR-1003", Name = "Teclado Mecânico Compacto ABNT2", Category = "Periféricos", Price = 279.50m, Stock = 18, Active = true },
                new LegacyProductDto { Sku = "AUR-1004", Name = "Monitor Ultrawide 29 Polegadas", Category = "Monitores", Price = 1299.00m, Stock = 9, Active = true },
                new LegacyProductDto { Sku = "AUR-1005", Name = "Mochila Executiva Impermeável", Category = "Acessórios", Price = 189.90m, Stock = 55, Active = true }
            };

            foreach (var p in initial)
            {
                _products[p.Sku] = p;
            }
        }
    }
}
