using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using StranglerProxy.Clients;
using StranglerProxy.Models;
using StranglerProxy.Routing;
using StranglerProxy.Services;

var builder = WebApplication.CreateBuilder(args);

var configState = new StranglerConfigState();
configState.Initialize(builder.Configuration);
builder.Services.AddSingleton(configState);
builder.Services.AddSingleton<StranglerMetrics>();
builder.Services.AddSingleton<LegacySimulatorClient>();

var modernBaseUrl = builder.Configuration["ModernApi:BaseUrl"] ?? "http://localhost:5101";
builder.Services.AddHttpClient<ModernApiClient>(client =>
{
    client.BaseAddress = new Uri(modernBaseUrl);
    client.Timeout = TimeSpan.FromSeconds(5);
});

builder.Services.AddReverseProxy()
    .LoadFromConfig(builder.Configuration.GetSection("ReverseProxy"));

const string serviceName = "Aurora.StranglerProxy";
builder.Services.AddOpenTelemetry()
    .ConfigureResource(r => r.AddService(serviceName))
    .WithTracing(tracing => tracing
        .AddAspNetCoreInstrumentation()
        .AddHttpClientInstrumentation())
    .WithMetrics(metrics => metrics
        .AddAspNetCoreInstrumentation()
        .AddHttpClientInstrumentation()
        .AddMeter(StranglerMetrics.MeterName));

builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy => policy.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod());
});

var app = builder.Build();
app.UseCors();

app.MapGet("/health", () => Results.Ok(new { status = "healthy", service = "StranglerProxy" }));

app.MapGet("/api/strangler/status", (StranglerConfigState state, StranglerMetrics metrics) =>
{
    return Results.Ok(new
    {
        config = state.Snapshot(),
        metrics = metrics.Snapshot()
    });
});

app.MapPost("/api/strangler/config", (
    UpdateStranglerConfigRequest request,
    StranglerConfigState state,
    StranglerMetrics metrics) =>
{
    var previous = state.Snapshot();
    var updated = state.Update(request);
    if (!previous.ForceLegacyRollback && updated.ForceLegacyRollback)
    {
        metrics.RecordRollbackTriggered();
    }

    return Results.Ok(updated);
});

app.MapGet("/api/catalog/products", async (
    HttpContext http,
    StranglerConfigState state,
    LegacySimulatorClient legacy,
    ModernApiClient modern,
    StranglerMetrics metrics,
    CancellationToken ct) =>
{
    var cfg = state.Snapshot();
    var mode = cfg.ForceLegacyRollback ? RouteMode.LegacyOnly : cfg.CatalogReadMode;

    if (mode == RouteMode.ModernOnly)
    {
        var items = await modern.GetProductsAsync(ct);
        metrics.RecordRouted("GetProducts", modern.SourceName);
        http.Response.Headers["X-Strangler-Source"] = modern.SourceName;
        return Results.Ok(items);
    }

    if (mode == RouteMode.ModernPrimary)
    {
        try
        {
            var items = await modern.GetProductsAsync(ct);
            metrics.RecordRouted("GetProducts", modern.SourceName);
            http.Response.Headers["X-Strangler-Source"] = modern.SourceName;
            return Results.Ok(items);
        }
        catch
        {
            // Safe fallback to legacy if modern is unavailable
            var fallback = await legacy.GetProductsAsync(ct);
            metrics.RecordRouted("GetProducts", legacy.SourceName);
            metrics.RecordRollbackTriggered();
            http.Response.Headers["X-Strangler-Source"] = "legacy-fallback";
            return Results.Ok(fallback);
        }
    }

    if (mode == RouteMode.ShadowCompare)
    {
        var legacyItems = await legacy.GetProductsAsync(ct);
        metrics.RecordRouted("GetProducts", legacy.SourceName);
        try
        {
            var modernItems = await modern.GetProductsAsync(ct);
            var report = ShadowComparator.CompareCatalog("GetProducts", legacyItems, modernItems);
            metrics.RecordShadowReport(report);
            http.Response.Headers["X-Strangler-Divergence"] = report.HasDivergence.ToString().ToLowerInvariant();
        }
        catch
        {
            // Shadow failure must never break the primary response
        }

        http.Response.Headers["X-Strangler-Source"] = legacy.SourceName;
        return Results.Ok(legacyItems);
    }

    var onlyLegacy = await legacy.GetProductsAsync(ct);
    metrics.RecordRouted("GetProducts", legacy.SourceName);
    http.Response.Headers["X-Strangler-Source"] = legacy.SourceName;
    return Results.Ok(onlyLegacy);
});

app.MapGet("/api/catalog/products/{sku}", async (
    string sku,
    HttpContext http,
    StranglerConfigState state,
    LegacySimulatorClient legacy,
    ModernApiClient modern,
    StranglerMetrics metrics,
    CancellationToken ct) =>
{
    var cfg = state.Snapshot();
    var mode = cfg.ForceLegacyRollback ? RouteMode.LegacyOnly : cfg.CatalogReadMode;

    if (mode is RouteMode.ModernOnly or RouteMode.ModernPrimary)
    {
        var item = await modern.GetProductBySkuAsync(sku, ct);
        metrics.RecordRouted("GetProductBySku", modern.SourceName);
        http.Response.Headers["X-Strangler-Source"] = modern.SourceName;
        return item is null ? Results.NotFound(new { error = "NotFound", sku }) : Results.Ok(item);
    }

    var legacyItem = await legacy.GetProductBySkuAsync(sku, ct);
    metrics.RecordRouted("GetProductBySku", legacy.SourceName);

    if (mode == RouteMode.ShadowCompare)
    {
        try
        {
            var modernItem = await modern.GetProductBySkuAsync(sku, ct);
            var report = ShadowComparator.CompareProduct("GetProductBySku", legacyItem, modernItem, sku);
            metrics.RecordShadowReport(report);
        }
        catch
        {
            // Shadow failure ignored
        }
    }

    http.Response.Headers["X-Strangler-Source"] = legacy.SourceName;
    return legacyItem is null ? Results.NotFound(new { error = "NotFound", sku }) : Results.Ok(legacyItem);
});

app.MapPatch("/api/catalog/products/{sku}/price", async (
    string sku,
    UpdatePricePayload payload,
    HttpContext http,
    StranglerConfigState state,
    LegacySimulatorClient legacy,
    ModernApiClient modern,
    StranglerMetrics metrics,
    CancellationToken ct) =>
{
    if (payload.Price <= 0)
        return Results.BadRequest(new { error = "Price must be greater than zero." });

    var cfg = state.Snapshot();
    var mode = cfg.ForceLegacyRollback ? RouteMode.LegacyOnly : cfg.PriceUpdateMode;

    if (mode is RouteMode.ModernOnly or RouteMode.ModernPrimary)
    {
        try
        {
            var updated = await modern.UpdatePriceAsync(sku, payload.Price, ct);
            metrics.RecordRouted("UpdatePrice", modern.SourceName);
            http.Response.Headers["X-Strangler-Source"] = modern.SourceName;
            return updated is null ? Results.NotFound(new { error = "NotFound", sku }) : Results.Ok(updated);
        }
        catch when (mode == RouteMode.ModernPrimary)
        {
            var fallback = await legacy.UpdatePriceAsync(sku, payload.Price, ct);
            metrics.RecordRouted("UpdatePrice", legacy.SourceName);
            metrics.RecordRollbackTriggered();
            http.Response.Headers["X-Strangler-Source"] = "legacy-fallback";
            return fallback is null ? Results.NotFound(new { error = "NotFound", sku }) : Results.Ok(fallback);
        }
    }

    var legacyUpdated = await legacy.UpdatePriceAsync(sku, payload.Price, ct);
    metrics.RecordRouted("UpdatePrice", legacy.SourceName);
    http.Response.Headers["X-Strangler-Source"] = legacy.SourceName;
    return legacyUpdated is null ? Results.NotFound(new { error = "NotFound", sku }) : Results.Ok(legacyUpdated);
});

app.MapPost("/api/orders", async (
    CreateOrderPayload payload,
    HttpContext http,
    StranglerConfigState state,
    LegacySimulatorClient legacy,
    ModernApiClient modern,
    StranglerMetrics metrics,
    CancellationToken ct) =>
{
    var cfg = state.Snapshot();
    var mode = cfg.ForceLegacyRollback ? RouteMode.LegacyOnly : cfg.OrderCreateMode;

    if (mode is RouteMode.ModernOnly or RouteMode.ModernPrimary)
    {
        var (ok, order, err) = await modern.CreateOrderAsync(payload, ct);
        metrics.RecordRouted("CreateOrder", modern.SourceName);
        http.Response.Headers["X-Strangler-Source"] = modern.SourceName;
        return ok ? Results.Created($"/api/orders/{order!.OrderId}", order) : Results.BadRequest(new { error = err });
    }

    var (legacyOk, legacyOrder, legacyErr) = await legacy.CreateOrderAsync(payload, ct);
    metrics.RecordRouted("CreateOrder", legacy.SourceName);
    http.Response.Headers["X-Strangler-Source"] = legacy.SourceName;
    return legacyOk
        ? Results.Created($"/api/orders/{legacyOrder!.OrderId}", legacyOrder)
        : Results.BadRequest(new { error = legacyErr });
});

app.MapReverseProxy();
app.Run();

public partial class Program;
