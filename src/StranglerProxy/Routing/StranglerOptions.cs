using System.Text.Json.Serialization;

namespace StranglerProxy.Routing;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum RouteMode
{
    LegacyOnly,
    ShadowCompare,
    ModernPrimary,
    ModernOnly
}

public sealed class StranglerConfigState
{
    private readonly object _sync = new();

    public RouteMode CatalogReadMode { get; private set; } = RouteMode.ShadowCompare;
    public RouteMode PriceUpdateMode { get; private set; } = RouteMode.ModernPrimary;
    public RouteMode OrderCreateMode { get; private set; } = RouteMode.LegacyOnly;
    public bool ForceLegacyRollback { get; private set; }

    public void Initialize(IConfiguration config)
    {
        lock (_sync)
        {
            if (Enum.TryParse<RouteMode>(config["Strangler:CatalogReadMode"], true, out var cat))
                CatalogReadMode = cat;
            if (Enum.TryParse<RouteMode>(config["Strangler:PriceUpdateMode"], true, out var price))
                PriceUpdateMode = price;
            if (Enum.TryParse<RouteMode>(config["Strangler:OrderCreateMode"], true, out var order))
                OrderCreateMode = order;
            ForceLegacyRollback = config.GetValue("Strangler:ForceLegacyRollback", false);
        }
    }

    public StranglerConfigSnapshot Snapshot()
    {
        lock (_sync)
        {
            return new StranglerConfigSnapshot(CatalogReadMode, PriceUpdateMode, OrderCreateMode, ForceLegacyRollback);
        }
    }

    public StranglerConfigSnapshot Update(UpdateStranglerConfigRequest request)
    {
        lock (_sync)
        {
            if (request.CatalogReadMode.HasValue) CatalogReadMode = request.CatalogReadMode.Value;
            if (request.PriceUpdateMode.HasValue) PriceUpdateMode = request.PriceUpdateMode.Value;
            if (request.OrderCreateMode.HasValue) OrderCreateMode = request.OrderCreateMode.Value;
            if (request.ForceLegacyRollback.HasValue) ForceLegacyRollback = request.ForceLegacyRollback.Value;
            return new StranglerConfigSnapshot(CatalogReadMode, PriceUpdateMode, OrderCreateMode, ForceLegacyRollback);
        }
    }
}

public sealed record StranglerConfigSnapshot(
    RouteMode CatalogReadMode,
    RouteMode PriceUpdateMode,
    RouteMode OrderCreateMode,
    bool ForceLegacyRollback);

public sealed record UpdateStranglerConfigRequest(
    RouteMode? CatalogReadMode = null,
    RouteMode? PriceUpdateMode = null,
    RouteMode? OrderCreateMode = null,
    bool? ForceLegacyRollback = null);
