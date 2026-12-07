# ADR 001 — Strangler Fig Routing Strategy and Feature Flag Rollback

- **Status:** Accepted
- **Date:** 2026-12-07
- **Context:** Varejo Aurora's legacy system (`.NET Framework 4.8` + `WCF` + `ASP.NET MVC`) centralizes catalog, pricing, and orders in an environment coupled to Windows/IIS. A full rewrite (*Big Bang*) would put sales operations at risk and make pricing regressions harder to detect.

## Decision

Adopt an HTTP compatibility layer (`StranglerProxy` in `.NET 10`) positioned at the edge between the frontend (`src/web`) and the backends, controlled by **granular per-capability feature flags**:

1. `CatalogReadMode`: `LegacyOnly` | `ShadowCompare` | `ModernPrimary` | `ModernOnly`
2. `PriceUpdateMode`: `LegacyOnly` | `ModernPrimary` | `ModernOnly`
3. `OrderCreateMode`: `LegacyOnly` | `ModernPrimary` | `ModernOnly`
4. `ForceLegacyRollback`: emergency boolean (*kill switch*) that immediately redirects all operations to the legacy module.

## Consequences

- **Positive:**
  - Allows migrating catalog reads first in shadow mode and price updates without interrupting orders.
  - Price or stock divergences between legacy and modern are measured in production via OpenTelemetry before permanently shutting down the old route.
  - Rollback takes milliseconds (no redeploy needed), simply by enabling `ForceLegacyRollback`.
- **Negative / Costs:**
  - During the `ShadowCompare` phase, read traffic is duplicated across both backends, and data must be kept in sync or expected divergences after migrating price writes must be tolerated.
  - In non-Windows environments (macOS/Linux), the proxy uses `LegacySimulatorClient` to emulate the legacy WCF contract.
