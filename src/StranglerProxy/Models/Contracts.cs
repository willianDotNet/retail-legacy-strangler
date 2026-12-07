namespace StranglerProxy.Models;

public sealed record ProductContract(
    string Sku,
    string Name,
    string Category,
    decimal Price,
    int Stock,
    bool Active);

public sealed record UpdatePricePayload(decimal Price);

public sealed record CreateOrderPayload(string Sku, int Quantity, string CustomerName);

public sealed record OrderResultContract(
    string OrderId,
    string Sku,
    int Quantity,
    decimal TotalAmount,
    DateTime CreatedAtUtc);

public sealed record DivergenceDetail(
    string Sku,
    string Field,
    string LegacyValue,
    string ModernValue);

public sealed record ShadowComparisonReport(
    DateTime TimestampUtc,
    string Operation,
    bool HasDivergence,
    IReadOnlyList<DivergenceDetail> Divergences);
