using System.Diagnostics.Metrics;
using Microsoft.EntityFrameworkCore;
using ModernCatalogApi.Data;
using ModernCatalogApi.Models;
using ModernCatalogApi.Services;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

var builder = WebApplication.CreateBuilder(args);

var useInMemory = builder.Configuration.GetValue("UseInMemoryDatabase", true);
var connectionString = builder.Configuration.GetConnectionString("CatalogDb");

builder.Services.AddDbContext<CatalogDbContext>(options =>
{
    if (useInMemory || string.IsNullOrWhiteSpace(connectionString))
    {
        options.UseInMemoryDatabase("AuroraModernCatalog");
    }
    else
    {
        options.UseSqlServer(connectionString);
    }
});

const string serviceName = "Aurora.ModernCatalogApi";
var meter = new Meter(serviceName, "1.0.0");
var priceUpdatesCounter = meter.CreateCounter<long>("modern.catalog.price_updates");
var ordersCreatedCounter = meter.CreateCounter<long>("modern.catalog.orders_created");

builder.Services.AddOpenTelemetry()
    .ConfigureResource(r => r.AddService(serviceName))
    .WithTracing(tracing => tracing.AddAspNetCoreInstrumentation())
    .WithMetrics(metrics => metrics
        .AddAspNetCoreInstrumentation()
        .AddMeter(serviceName));

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<CatalogDbContext>();
    await CatalogSeeder.EnsureSeededAsync(db);
}

app.MapGet("/health", () => Results.Ok(new { status = "healthy", service = "ModernCatalogApi" }));

app.MapGet("/api/catalog/products", async (CatalogDbContext db, CancellationToken ct) =>
{
    var items = await db.Products
        .AsNoTracking()
        .OrderBy(p => p.Sku)
        .Select(p => new ProductDto(p.Sku, p.Name, p.Category, p.Price, p.Stock, p.Active))
        .ToListAsync(ct);
    return Results.Ok(items);
});

app.MapGet("/api/catalog/products/{sku}", async (string sku, CatalogDbContext db, CancellationToken ct) =>
{
    var product = await db.Products
        .AsNoTracking()
        .FirstOrDefaultAsync(p => p.Sku == sku, ct);

    return product is null
        ? Results.NotFound(new { error = "NotFound", sku })
        : Results.Ok(new ProductDto(product.Sku, product.Name, product.Category, product.Price, product.Stock, product.Active));
});

app.MapPatch("/api/catalog/products/{sku}/price", async (
    string sku,
    UpdatePriceRequest request,
    CatalogDbContext db,
    CancellationToken ct) =>
{
    if (request.Price <= 0)
    {
        return Results.BadRequest(new { error = "Price must be greater than zero." });
    }

    var product = await db.Products.FirstOrDefaultAsync(p => p.Sku == sku, ct);
    if (product is null)
    {
        return Results.NotFound(new { error = "NotFound", sku });
    }

    product.Price = decimal.Round(request.Price, 2);
    product.UpdatedAtUtc = DateTime.UtcNow;
    await db.SaveChangesAsync(ct);

    priceUpdatesCounter.Add(1, new KeyValuePair<string, object?>("sku", sku));

    return Results.Ok(new ProductDto(product.Sku, product.Name, product.Category, product.Price, product.Stock, product.Active));
});

app.MapPost("/api/orders", async (
    CreateOrderRequest request,
    CatalogDbContext db,
    CancellationToken ct) =>
{
    if (request.Quantity <= 0)
    {
        return Results.BadRequest(new { error = "Quantity must be greater than zero." });
    }

    var product = await db.Products.FirstOrDefaultAsync(p => p.Sku == request.Sku, ct);
    if (product is null)
    {
        return Results.NotFound(new { error = "NotFound", sku = request.Sku });
    }

    if (product.Stock < request.Quantity)
    {
        return Results.Conflict(new { error = "InsufficientStock", available = product.Stock });
    }

    product.Stock -= request.Quantity;
    product.UpdatedAtUtc = DateTime.UtcNow;

    var order = new Order
    {
        OrderId = $"MOD-{Guid.NewGuid().ToString("N")[..8].ToUpperInvariant()}",
        Sku = product.Sku,
        Quantity = request.Quantity,
        UnitPrice = product.Price,
        TotalAmount = decimal.Round(product.Price * request.Quantity, 2),
        CustomerName = string.IsNullOrWhiteSpace(request.CustomerName) ? "Cliente Aurora" : request.CustomerName.Trim(),
        CreatedAtUtc = DateTime.UtcNow
    };

    db.Orders.Add(order);
    await db.SaveChangesAsync(ct);

    ordersCreatedCounter.Add(1, new KeyValuePair<string, object?>("sku", product.Sku));

    return Results.Created($"/api/orders/{order.OrderId}",
        new OrderResultDto(order.OrderId, order.Sku, order.Quantity, order.TotalAmount, order.CreatedAtUtc));
});

app.Run();

public partial class Program;
