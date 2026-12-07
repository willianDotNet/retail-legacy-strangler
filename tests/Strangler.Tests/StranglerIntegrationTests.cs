extern alias ModernApi;
extern alias ProxyApi;

using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using ModernApi::ModernCatalogApi.Data;
using ProxyApi::StranglerProxy.Clients;
using ProxyApi::StranglerProxy.Models;
using ProxyApi::StranglerProxy.Routing;
using ProxyApi::StranglerProxy.Services;

namespace Strangler.Tests;

public sealed class StranglerIntegrationTests
{
    private static WebApplicationFactory<ModernApi::Program> CreateModernFactory()
    {
        var dbName = $"AuroraTestDb-{Guid.NewGuid():N}";
        return new WebApplicationFactory<ModernApi::Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<DbContextOptions<CatalogDbContext>>();
                services.RemoveAll<CatalogDbContext>();
                services.AddDbContext<CatalogDbContext>(opts => opts.UseInMemoryDatabase(dbName));
            });
        });
    }

    private static WebApplicationFactory<ProxyApi::Program> CreateProxyFactory(HttpClient modernHttpClient)
    {
        return new WebApplicationFactory<ProxyApi::Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<ModernApiClient>();
                services.AddSingleton(new ModernApiClient(modernHttpClient));
            });
        });
    }

    [Fact]
    public async Task ContractParity_LegacyAndModernReturnSameInitialCatalog()
    {
        using var modernFactory = CreateModernFactory();
        var modernClient = modernFactory.CreateClient();
        var modernProducts = await modernClient.GetFromJsonAsync<List<ProductContract>>("/api/catalog/products");

        var legacySimulator = new LegacySimulatorClient();
        var legacyProducts = await legacySimulator.GetProductsAsync();

        Assert.NotNull(modernProducts);
        Assert.Equal(legacyProducts.Count, modernProducts.Count);

        var report = ShadowComparator.CompareCatalog("ContractParity", legacyProducts, modernProducts);
        Assert.False(report.HasDivergence);
        Assert.Empty(report.Divergences);
    }

    [Fact]
    public void ShadowComparator_DetectsPriceAndStockDivergence()
    {
        var legacy = new List<ProductContract>
        {
            new("AUR-1001", "Cafeteira Expresso Aurora Inox", "Eletroportáteis", 499.90m, 24, true)
        };
        var modern = new List<ProductContract>
        {
            new("AUR-1001", "Cafeteira Expresso Aurora Inox", "Eletroportáteis", 549.90m, 20, true)
        };

        var report = ShadowComparator.CompareCatalog("GetProducts", legacy, modern);

        Assert.True(report.HasDivergence);
        Assert.Equal(2, report.Divergences.Count);
        Assert.Contains(report.Divergences, d => d.Field == "Price" && d.LegacyValue == "499.90" && d.ModernValue == "549.90");
        Assert.Contains(report.Divergences, d => d.Field == "Stock" && d.LegacyValue == "24" && d.ModernValue == "20");
    }

    [Fact]
    public async Task PriceUpdateMigration_And_ShadowDivergenceDetection_WorkEndToEnd()
    {
        using var modernFactory = CreateModernFactory();
        var modernClient = modernFactory.CreateClient();
        using var proxyFactory = CreateProxyFactory(modernClient);
        var proxyClient = proxyFactory.CreateClient();

        // 1. Ensure ShadowCompare for reads and ModernPrimary for price updates
        var cfgResponse = await proxyClient.PostAsJsonAsync("/api/strangler/config",
            new UpdateStranglerConfigRequest(
                CatalogReadMode: RouteMode.ShadowCompare,
                PriceUpdateMode: RouteMode.ModernPrimary,
                ForceLegacyRollback: false));
        cfgResponse.EnsureSuccessStatusCode();

        // 2. Migrate price update for AUR-1003 to Modern API
        var patchResponse = await proxyClient.PatchAsJsonAsync("/api/catalog/products/AUR-1003/price", new { price = 319.90m });
        patchResponse.EnsureSuccessStatusCode();
        Assert.Equal("modern", patchResponse.Headers.GetValues("X-Strangler-Source").Single());

        var updatedProduct = await patchResponse.Content.ReadFromJsonAsync<ProductContract>();
        Assert.NotNull(updatedProduct);
        Assert.Equal(319.90m, updatedProduct.Price);

        // 3. Read catalog in ShadowCompare mode -> legacy still has 279.50 while modern has 319.90 => divergence recorded
        var getResponse = await proxyClient.GetAsync("/api/catalog/products");
        getResponse.EnsureSuccessStatusCode();
        Assert.Equal("true", getResponse.Headers.GetValues("X-Strangler-Divergence").Single());

        var status = await proxyClient.GetFromJsonAsync<StatusPayload>("/api/strangler/status");
        Assert.NotNull(status);
        Assert.True(status.Metrics.ShadowDivergences >= 1);
    }

    [Fact]
    public async Task SafeRollback_ForceLegacyRollbackRoutesAllTrafficToLegacy()
    {
        using var modernFactory = CreateModernFactory();
        var modernClient = modernFactory.CreateClient();
        using var proxyFactory = CreateProxyFactory(modernClient);
        var proxyClient = proxyFactory.CreateClient();

        // Set modern-only first
        await proxyClient.PostAsJsonAsync("/api/strangler/config",
            new UpdateStranglerConfigRequest(
                CatalogReadMode: RouteMode.ModernOnly,
                PriceUpdateMode: RouteMode.ModernOnly,
                ForceLegacyRollback: false));

        // Trigger emergency rollback
        var rollbackResp = await proxyClient.PostAsJsonAsync("/api/strangler/config",
            new UpdateStranglerConfigRequest(ForceLegacyRollback: true));
        rollbackResp.EnsureSuccessStatusCode();

        var readResp = await proxyClient.GetAsync("/api/catalog/products");
        readResp.EnsureSuccessStatusCode();
        Assert.Equal("legacy", readResp.Headers.GetValues("X-Strangler-Source").Single());

        var patchResp = await proxyClient.PatchAsJsonAsync("/api/catalog/products/AUR-1002/price", new { price = 359.00m });
        patchResp.EnsureSuccessStatusCode();
        Assert.Equal("legacy", patchResp.Headers.GetValues("X-Strangler-Source").Single());

        var status = await proxyClient.GetFromJsonAsync<StatusPayload>("/api/strangler/status");
        Assert.NotNull(status);
        Assert.True(status.Config.ForceLegacyRollback);
        Assert.True(status.Metrics.RollbacksTriggered >= 1);
    }

    [Fact]
    public async Task SafeFallback_WhenModernIsUnreachableInModernPrimary_FallsBackToLegacy()
    {
        var brokenHandler = new ThrowingHttpMessageHandler();
        var brokenModernHttp = new HttpClient(brokenHandler) { BaseAddress = new Uri("http://localhost:59999") };

        using var proxyFactory = CreateProxyFactory(brokenModernHttp);
        var proxyClient = proxyFactory.CreateClient();

        await proxyClient.PostAsJsonAsync("/api/strangler/config",
            new UpdateStranglerConfigRequest(CatalogReadMode: RouteMode.ModernPrimary, ForceLegacyRollback: false));

        var response = await proxyClient.GetAsync("/api/catalog/products");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("legacy-fallback", response.Headers.GetValues("X-Strangler-Source").Single());
    }

    private sealed class ThrowingHttpMessageHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => throw new HttpRequestException("Simulated modern API outage");
    }

    private sealed record StatusPayload(StranglerConfigSnapshot Config, StranglerMetricsSnapshot Metrics);
}
