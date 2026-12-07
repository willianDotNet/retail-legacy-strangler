namespace ModernCatalogApi.Models;

public sealed class Product
{
    public int Id { get; set; }
    public string Sku { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public decimal Price { get; set; }
    public int Stock { get; set; }
    public bool Active { get; set; } = true;
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
}

public sealed class Order
{
    public int Id { get; set; }
    public string OrderId { get; set; } = string.Empty;
    public string Sku { get; set; } = string.Empty;
    public int Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal TotalAmount { get; set; }
    public string CustomerName { get; set; } = string.Empty;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}

public sealed record ProductDto(
    string Sku,
    string Name,
    string Category,
    decimal Price,
    int Stock,
    bool Active);

public sealed record UpdatePriceRequest(decimal Price);

public sealed record CreateOrderRequest(string Sku, int Quantity, string CustomerName);

public sealed record OrderResultDto(
    string OrderId,
    string Sku,
    int Quantity,
    decimal TotalAmount,
    DateTime CreatedAtUtc);
