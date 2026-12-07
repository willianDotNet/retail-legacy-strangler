# Evolution and Safe Legacy Shutdown Plan

The **Varejo Aurora** transition follows four incremental stages, guided by OpenTelemetry metrics:

## Phase 1 — Baseline and Contract (MVP)
- Expose `GET /api/catalog/products` through `StranglerProxy` initially in `LegacyOnly`.
- Ensure `ModernCatalogApi` satisfies the same JSON contract and passes parity tests (`tests/Strangler.Tests`).

## Phase 2 — Parallel Read (*Shadow Compare*)
- Switch `CatalogReadMode` to `ShadowCompare`.
- The client continues receiving the legacy response (or modern, once promoted to primary), while `ShadowComparator` compares SKU, name, price, stock, and active status.
- Exit criterion: **0 unexplained divergences** during the observation window.

## Phase 3 — Price Write Migration (MVP)
- Switch `PriceUpdateMode` to `ModernPrimary` (or `ModernOnly` after validation).
- From this point on, price updates happen in `ModernCatalogApi`'s SQL Server.
- If the legacy system has not yet received replication, `ShadowComparator` will record expected price divergences until synchronization or legacy read shutdown.
- If any business error or inconsistency occurs, trigger `ForceLegacyRollback = true`.

## Phase 4 — Safe Shutdown of the Old Route
- Promote `CatalogReadMode`, `PriceUpdateMode`, and `OrderCreateMode` to `ModernOnly`.
- Monitor for zero traffic on the legacy adapter (`strangler.requests.routed{target="legacy"} == 0`).
- Safely archive/decommission the WCF service in `src/LegacyWindows/`.
