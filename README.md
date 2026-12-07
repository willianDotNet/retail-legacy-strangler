# Varejo Aurora — `retail-legacy-strangler`

Architectural simulation of the **Strangler Fig** pattern applied to the gradual modernization of a legacy retail system (**Varejo Aurora**), responsible for product catalog, price lookup/updates, and order registration.

A compatibility layer (`StranglerProxy`) intercepts store operations and routes traffic in a controlled manner between the legacy module and the new REST API, without interrupting sales.

---

## Context and Technological Motivation

The *Strangler Fig* pattern solves a concrete architectural problem without relying on a full rewrite (*Big Bang*): **protecting critical purchasing and pricing operations during the gradual replacement of a legacy monolith**.

| Technology | Role in Project | Why It Was Chosen |
| :--- | :--- | :--- |
| **C# / .NET Framework 4.8 / WCF / ASP.NET MVC** | Original legacy module (`src/LegacyWindows`) | Makes explicit the typical technological constraints of older enterprise systems (coupling to Windows, IIS, SOAP/WCF contracts, and MVC 5). |
| **.NET 10 / ASP.NET Core REST API** | New target service (`src/ModernCatalogApi`) and Proxy (`src/StranglerProxy`) | Demonstrates the target modern architecture: lightweight, cross-platform REST APIs with feature flags, parallel comparison (*shadow traffic*), and instant rollback. |
| **Entity Framework Core + SQL Server** | Persistence for the modern service | Models the target relational database with SQL Server support in production/Docker and an `InMemory` fallback for fast execution in dev/tests. |
| **OpenTelemetry** | Metrics and tracing in the Proxy and API | Highlights why **observability and divergence metrics** matter more than just rewriting code: they allow measuring parity before shutting down the old route. |
| **React + TypeScript (Vite)** | Storefront, price admin, and Strangler dashboard (`src/web`) | Modern interface that consumes `StranglerProxy` exclusively, allowing you to visualize routing, simulate divergences, and trigger rollback in real time. |
| **Docker / GitHub Actions** | Packaging and CI | Ensures reproducibility of the modern services and automated execution of contract and parity tests. |

> [!IMPORTANT]
> **Windows execution limitation for the legacy module:**
> The project in `src/LegacyWindows/` uses **.NET Framework 4.8**, **WCF** (`System.ServiceModel`), and **ASP.NET MVC 5**—technologies that depend on Windows and IIS/.NET Framework and **do not compile or run natively on macOS or Linux**.
>
> To allow the entire *Strangler Fig* flow (feature-flag routing, parallel *shadow* comparison, divergence detection, and rollback) to be executed and tested on **macOS, Linux, and Docker**, `StranglerProxy` includes a **cross-platform Legacy Simulator/Adapter** (`LegacySimulatorClient`) that faithfully reproduces the contract and initial data of the legacy WCF service. On Windows environments, the proxy can be pointed directly to the WCF/MVC endpoint in `src/LegacyWindows/`.

---

## Scope: MVP and Evolution

- **MVP:**
  - Query the same catalog (`GET /api/catalog/products`) across two implementations (Legacy and Modern) through `StranglerProxy`.
  - Migrate price updates (`PATCH /api/catalog/products/{sku}/price`) to the modern API with a feature flag and rollback capability.
- **Evolution:**
  - **Contract tests** ensuring payload parity between Legacy and Modern (`tests/Strangler.Tests`).
  - **Parallel comparison (*Shadow Comparison*)**: the proxy queries both backends, responds with the configured primary, and compares prices/names/stock in the background.
  - **Divergence metrics via OpenTelemetry**: counters for routed requests, comparisons executed, divergences detected, and rollback triggers.
  - **Safe shutdown of the old route**: admin dashboard and endpoint to switch routing (`LegacyOnly`, `ShadowCompare`, `ModernPrimary`, `ModernOnly`) and force `ForceLegacyRollback` at any time.

---

## Repository Structure

```text
retail-legacy-strangler/
├── .github/workflows/ci.yml       # CI pipeline (.NET 10 + TypeScript)
├── docs/
│   ├── adr/001-strangler-fig-routing.md
│   ├── architecture.md            # Mermaid architecture and flow diagrams
│   ├── evolution.md               # Evolution and decommissioning plan
│   └── trade-offs.md              # Architectural decisions and trade-offs
├── samples/
│   └── catalog-seed.json          # Initial product seed data for Varejo Aurora
├── src/
│   ├── LegacyWindows/             # Legacy module (.NET Framework 4.8, WCF, ASP.NET MVC - Windows only)
│   ├── ModernCatalogApi/          # Modern API (.NET 10, EF Core, SQL Server / InMemory, OpenTelemetry)
│   ├── StranglerProxy/            # Strangler layer (.NET 10, feature flags, shadow compare, OTel, legacy simulator)
│   └── web/                       # React + TypeScript + Vite frontend
├── tests/
│   └── Strangler.Tests/           # xUnit tests for contract, parity, divergence, and rollback
├── .env.example
├── docker-compose.yml
└── retail-legacy-strangler.slnx
```

---

## How to Run Locally

### Prerequisites
- [.NET 10 SDK](https://dotnet.microsoft.com/)
- [Node.js 20+](https://nodejs.org/) and `npm`
- (Optional) Docker and Docker Compose to spin up SQL Server + all services in containers

### 1. Run automated tests (.NET 10)
From the repository root:
```bash
dotnet test retail-legacy-strangler.slnx
```

### 2. Run services locally (without Docker)
Open three terminals at the repository root:

**Terminal 1 — Modern API (`.NET 10`, uses `InMemory` database by default if `ConnectionStrings__CatalogDb` is not set):**
```bash
dotnet run --project src/ModernCatalogApi/ModernCatalogApi.csproj --urls http://localhost:5101
```

**Terminal 2 — Strangler Proxy (`.NET 10`, port `5100`):**
```bash
ModernApi__BaseUrl=http://localhost:5101 dotnet run --project src/StranglerProxy/StranglerProxy.csproj --urls http://localhost:5100
```

**Terminal 3 — React + TypeScript Frontend:**
```bash
cd src/web
npm install
npm run dev
```
Open `http://localhost:5173` in your browser. Vite automatically proxies `/api` to `http://localhost:5100`.

### 3. Run with Docker Compose (includes SQL Server)
```bash
cp .env.example .env
docker compose up --build
```
- Frontend: `http://localhost:5173`
- Strangler Proxy: `http://localhost:5100`
- Modern Catalog API: `http://localhost:5101`
- SQL Server: `localhost:1433`

### 4. Run the real legacy component (Windows only)
On a Windows machine with Visual Studio / MSBuild and .NET Framework 4.8:
1. Open `src/LegacyWindows/LegacyRetail.csproj` in Visual Studio.
2. Publish or run on IIS Express (e.g., `http://localhost:5200`).
3. Configure `StranglerProxy` to use the HTTP/WCF adapter pointing to the Windows host instead of the built-in simulator.

---

## Main `StranglerProxy` Endpoints

| Method | Route | Description |
| :--- | :--- | :--- |
| `GET` | `/api/catalog/products` | Lists products (routed according to `CatalogReadMode`, with optional *shadow compare*). |
| `GET` | `/api/catalog/products/{sku}` | Looks up a product by SKU. |
| `PATCH` | `/api/catalog/products/{sku}/price` | Updates price (routed according to `PriceUpdateMode`). |
| `POST` | `/api/orders` | Creates an order in the configured backend. |
| `GET` | `/api/strangler/status` | Returns current feature flag configuration, divergence metrics, and recent diffs. |
| `POST` | `/api/strangler/config` | Updates feature flags at runtime (e.g., enabling `ForceLegacyRollback`). |

---

## Additional Documentation
- [Architecture and Diagrams](docs/architecture.md)
- [ADR 001 — Strangler Fig Routing Strategy](docs/adr/001-strangler-fig-routing.md)
- [Architectural Trade-offs](docs/trade-offs.md)
- [Legacy Evolution and Shutdown Guide](docs/evolution.md)
