# Architecture — Varejo Aurora (`retail-legacy-strangler`)

The architecture applies the **Strangler Fig** pattern to decouple store clients (React Frontend and external consumers) from the underlying implementation, allowing operations to be migrated one by one with parity verification.

## Component Overview

```mermaid
flowchart LR
    Web["React + TypeScript Frontend"] -->|HTTP/JSON| Proxy["StranglerProxy (.NET 10)"]
    Proxy -->|"Feature Flag / Shadow"| Modern["ModernCatalogApi (.NET 10 + EF Core)"]
    Proxy -->|"Fallback / Comparison"| LegacyAdapter["LegacySimulatorClient (macOS/Linux/Docker)"]
    Proxy -.->|"Windows Only (WCF/MVC)"| LegacyWin["LegacyWindows (.NET Framework 4.8)"]
    Modern --> DB[("SQL Server / InMemory")]
    Proxy -->|Metrics and Traces| OTel["OpenTelemetry"]
    Modern -->|Metrics and Traces| OTel
```

## Parallel Comparison Flow (*Shadow Compare*)

When a route is configured in `ShadowCompare`, `StranglerProxy` executes the call against the primary backend (to respond to the client without altering the functional SLA) and, in parallel, queries the secondary backend to audit contract, price, or stock divergences.

```mermaid
sequenceDiagram
    participant C as Client (Web/API)
    participant P as StranglerProxy
    participant L as Legacy (Simulator/WCF)
    participant M as ModernCatalogApi
    participant O as OpenTelemetry

    C->>P: GET /api/catalog/products
    alt ForceLegacyRollback = true
        P->>L: Query catalog
        L-->>P: Product list (Legacy)
        P-->>C: 200 OK (source: legacy)
    else CatalogReadMode = ShadowCompare
        par Primary and Shadow Calls
            P->>L: Query catalog (Primary)
            P->>M: Query catalog (Shadow)
        end
        P->>P: ShadowComparator.Compare(legacy, modern)
        alt Divergence detected
            P->>O: Increment strangler.shadow.divergences
        else Parity confirmed
            P->>O: Increment strangler.shadow.matches
        end
        P-->>C: 200 OK (Primary response + X-Strangler-Source header)
    end
```
