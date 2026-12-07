using System.Collections.Concurrent;
using System.Diagnostics.Metrics;
using System.Globalization;
using StranglerProxy.Models;

namespace StranglerProxy.Services;

public sealed class StranglerMetrics
{
    public const string MeterName = "Aurora.StranglerProxy";

    private readonly Counter<long> _routedCounter;
    private readonly Counter<long> _shadowMatchesCounter;
    private readonly Counter<long> _shadowDivergencesCounter;
    private readonly Counter<long> _rollbackCounter;

    private long _totalRouted;
    private long _legacyRouted;
    private long _modernRouted;
    private long _shadowMatches;
    private long _shadowDivergences;
    private long _rollbacks;
    private readonly ConcurrentQueue<ShadowComparisonReport> _recentReports = new();

    public StranglerMetrics(IMeterFactory meterFactory)
    {
        var meter = meterFactory.Create(MeterName, "1.0.0");
        _routedCounter = meter.CreateCounter<long>("strangler.requests.routed");
        _shadowMatchesCounter = meter.CreateCounter<long>("strangler.shadow.matches");
        _shadowDivergencesCounter = meter.CreateCounter<long>("strangler.shadow.divergences");
        _rollbackCounter = meter.CreateCounter<long>("strangler.rollbacks.triggered");
    }

    public void RecordRouted(string operation, string target)
    {
        Interlocked.Increment(ref _totalRouted);
        if (target == "legacy") Interlocked.Increment(ref _legacyRouted);
        else Interlocked.Increment(ref _modernRouted);

        _routedCounter.Add(1,
            new KeyValuePair<string, object?>("operation", operation),
            new KeyValuePair<string, object?>("target", target));
    }

    public void RecordShadowReport(ShadowComparisonReport report)
    {
        if (report.HasDivergence)
        {
            Interlocked.Increment(ref _shadowDivergences);
            _shadowDivergencesCounter.Add(1, new KeyValuePair<string, object?>("operation", report.Operation));
        }
        else
        {
            Interlocked.Increment(ref _shadowMatches);
            _shadowMatchesCounter.Add(1, new KeyValuePair<string, object?>("operation", report.Operation));
        }

        _recentReports.Enqueue(report);
        while (_recentReports.Count > 20 && _recentReports.TryDequeue(out _)) { }
    }

    public void RecordRollbackTriggered()
    {
        Interlocked.Increment(ref _rollbacks);
        _rollbackCounter.Add(1);
    }

    public StranglerMetricsSnapshot Snapshot() => new(
        Interlocked.Read(ref _totalRouted),
        Interlocked.Read(ref _legacyRouted),
        Interlocked.Read(ref _modernRouted),
        Interlocked.Read(ref _shadowMatches),
        Interlocked.Read(ref _shadowDivergences),
        Interlocked.Read(ref _rollbacks),
        _recentReports.Reverse().ToList());
}

public sealed record StranglerMetricsSnapshot(
    long TotalRouted,
    long LegacyRouted,
    long ModernRouted,
    long ShadowMatches,
    long ShadowDivergences,
    long RollbacksTriggered,
    IReadOnlyList<ShadowComparisonReport> RecentComparisons);

public static class ShadowComparator
{
    public static ShadowComparisonReport CompareCatalog(
        string operation,
        IReadOnlyList<ProductContract> legacy,
        IReadOnlyList<ProductContract> modern)
    {
        var divergences = new List<DivergenceDetail>();
        var legacyBySku = legacy.ToDictionary(p => p.Sku, StringComparer.OrdinalIgnoreCase);
        var modernBySku = modern.ToDictionary(p => p.Sku, StringComparer.OrdinalIgnoreCase);

        foreach (var sku in legacyBySku.Keys.Union(modernBySku.Keys, StringComparer.OrdinalIgnoreCase).OrderBy(s => s))
        {
            var hasLegacy = legacyBySku.TryGetValue(sku, out var l);
            var hasModern = modernBySku.TryGetValue(sku, out var m);

            if (!hasLegacy)
            {
                divergences.Add(new DivergenceDetail(sku, "Existence", "Missing", "Present"));
                continue;
            }

            if (!hasModern)
            {
                divergences.Add(new DivergenceDetail(sku, "Existence", "Present", "Missing"));
                continue;
            }

            CompareSingle(l!, m!, divergences);
        }

        return new ShadowComparisonReport(DateTime.UtcNow, operation, divergences.Count > 0, divergences);
    }

    public static ShadowComparisonReport CompareProduct(
        string operation,
        ProductContract? legacy,
        ProductContract? modern,
        string sku)
    {
        var divergences = new List<DivergenceDetail>();
        if (legacy is null && modern is null)
            return new ShadowComparisonReport(DateTime.UtcNow, operation, false, divergences);

        if (legacy is null)
        {
            divergences.Add(new DivergenceDetail(sku, "Existence", "Missing", "Present"));
        }
        else if (modern is null)
        {
            divergences.Add(new DivergenceDetail(sku, "Existence", "Present", "Missing"));
        }
        else
        {
            CompareSingle(legacy, modern, divergences);
        }

        return new ShadowComparisonReport(DateTime.UtcNow, operation, divergences.Count > 0, divergences);
    }

    private static void CompareSingle(ProductContract l, ProductContract m, List<DivergenceDetail> divergences)
    {
        if (!string.Equals(l.Name, m.Name, StringComparison.Ordinal))
            divergences.Add(new DivergenceDetail(l.Sku, "Name", l.Name, m.Name));

        if (l.Price != m.Price)
            divergences.Add(new DivergenceDetail(
                l.Sku,
                "Price",
                l.Price.ToString("F2", CultureInfo.InvariantCulture),
                m.Price.ToString("F2", CultureInfo.InvariantCulture)));

        if (l.Stock != m.Stock)
            divergences.Add(new DivergenceDetail(
                l.Sku,
                "Stock",
                l.Stock.ToString(CultureInfo.InvariantCulture),
                m.Stock.ToString(CultureInfo.InvariantCulture)));

        if (l.Active != m.Active)
            divergences.Add(new DivergenceDetail(l.Sku, "Active", l.Active.ToString(), m.Active.ToString()));
    }
}
