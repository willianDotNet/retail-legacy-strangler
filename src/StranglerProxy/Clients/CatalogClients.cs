using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using StranglerProxy.Models;

namespace StranglerProxy.Clients;

public interface ICatalogBackendClient
{
    string SourceName { get; }
    Task<IReadOnlyList<ProductContract>> GetProductsAsync(CancellationToken ct = default);
    Task<ProductContract?> GetProductBySkuAsync(string sku, CancellationToken ct = default);
    Task<ProductContract?> UpdatePriceAsync(string sku, decimal newPrice, CancellationToken ct = default);
    Task<(bool Success, OrderResultContract? Order, string? Error)> CreateOrderAsync(CreateOrderPayload payload, CancellationToken ct = default);
}

/// <summary>
/// Cross-platform simulator/adapter for the Windows-only .NET Framework 4.8 WCF/MVC legacy module.
/// </summary>
public sealed class LegacySimulatorClient : ICatalogBackendClient
{
    private readonly ConcurrentDictionary<string, ProductContract> _products = new(StringComparer.OrdinalIgnoreCase);

    public string SourceName => "legacy";

    public LegacySimulatorClient()
    {
        var seed = new[]
        {
            new ProductContract("AUR-1001", "Cafeteira Expresso Aurora Inox", "Eletroportáteis", 499.90m, 24, true),
            new ProductContract("AUR-1002", "Fone Bluetooth Noise Cancelling", "Áudio", 349.00m, 42, true),
            new ProductContract("AUR-1003", "Teclado Mecânico Compacto ABNT2", "Periféricos", 279.50m, 18, true),
            new ProductContract("AUR-1004", "Monitor Ultrawide 29 Polegadas", "Monitores", 1299.00m, 9, true),
            new ProductContract("AUR-1005", "Mochila Executiva Impermeável", "Acessórios", 189.90m, 55, true)
        };

        foreach (var item in seed)
        {
            _products[item.Sku] = item;
        }
    }

    public Task<IReadOnlyList<ProductContract>> GetProductsAsync(CancellationToken ct = default)
    {
        IReadOnlyList<ProductContract> list = _products.Values.OrderBy(p => p.Sku).ToList();
        return Task.FromResult(list);
    }

    public Task<ProductContract?> GetProductBySkuAsync(string sku, CancellationToken ct = default)
    {
        _products.TryGetValue(sku, out var product);
        return Task.FromResult(product);
    }

    public Task<ProductContract?> UpdatePriceAsync(string sku, decimal newPrice, CancellationToken ct = default)
    {
        if (!_products.TryGetValue(sku, out var current))
        {
            return Task.FromResult<ProductContract?>(null);
        }

        var updated = current with { Price = decimal.Round(newPrice, 2) };
        _products[sku] = updated;
        return Task.FromResult<ProductContract?>(updated);
    }

    public Task<(bool Success, OrderResultContract? Order, string? Error)> CreateOrderAsync(CreateOrderPayload payload, CancellationToken ct = default)
    {
        if (payload.Quantity <= 0)
            return Task.FromResult<(bool, OrderResultContract?, string?)>((false, null, "Quantity must be greater than zero."));

        if (!_products.TryGetValue(payload.Sku, out var product))
            return Task.FromResult<(bool, OrderResultContract?, string?)>((false, null, $"SKU '{payload.Sku}' not found."));

        if (product.Stock < payload.Quantity)
            return Task.FromResult<(bool, OrderResultContract?, string?)>((false, null, "Insufficient legacy stock."));

        _products[payload.Sku] = product with { Stock = product.Stock - payload.Quantity };
        var order = new OrderResultContract(
            $"LEG-{Guid.NewGuid().ToString("N")[..8].ToUpperInvariant()}",
            product.Sku,
            payload.Quantity,
            decimal.Round(product.Price * payload.Quantity, 2),
            DateTime.UtcNow);

        return Task.FromResult<(bool, OrderResultContract?, string?)>((true, order, null));
    }
}

public sealed class ModernApiClient(HttpClient httpClient) : ICatalogBackendClient
{
    public string SourceName => "modern";

    public async Task<IReadOnlyList<ProductContract>> GetProductsAsync(CancellationToken ct = default)
    {
        var result = await httpClient.GetFromJsonAsync<List<ProductContract>>("/api/catalog/products", ct);
        return result ?? [];
    }

    public async Task<ProductContract?> GetProductBySkuAsync(string sku, CancellationToken ct = default)
    {
        var response = await httpClient.GetAsync($"/api/catalog/products/{Uri.EscapeDataString(sku)}", ct);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<ProductContract>(ct);
    }

    public async Task<ProductContract?> UpdatePriceAsync(string sku, decimal newPrice, CancellationToken ct = default)
    {
        var response = await httpClient.PatchAsJsonAsync(
            $"/api/catalog/products/{Uri.EscapeDataString(sku)}/price",
            new UpdatePricePayload(newPrice),
            ct);

        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<ProductContract>(ct);
    }

    public async Task<(bool Success, OrderResultContract? Order, string? Error)> CreateOrderAsync(CreateOrderPayload payload, CancellationToken ct = default)
    {
        var response = await httpClient.PostAsJsonAsync("/api/orders", payload, ct);
        if (!response.IsSuccessStatusCode)
        {
            var err = await response.Content.ReadAsStringAsync(ct);
            return (false, null, err);
        }

        var order = await response.Content.ReadFromJsonAsync<OrderResultContract>(ct);
        return (true, order, null);
    }
}
