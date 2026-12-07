# Architectural Trade-offs

| Decision | Rejected Alternative | Why We Chose This Approach | Risk / Mitigation |
| :--- | :--- | :--- | :--- |
| **Dedicated Strangler Proxy in .NET 10** | Rewriting the entire monolith before going to production (*Big Bang*) | Reduces risk of sales downtime and allows validating contracts operation by operation. | Additional latency of one HTTP hop (~1-3ms on local network); mitigated with reusable `HttpClient` and short timeouts. |
| **In-memory feature flags with configuration API** | Redeploying environment variables on every mode switch | Allows demonstrating instant rollback and automated route-switching tests without restarting the process. | In a real multi-instance cluster, requires a distributed store (Redis/App Configuration). |
| **Built-in cross-platform Legacy Simulator** | Requiring a Windows/IIS VM to run any test | Allows developers on macOS, Linux, and GitHub Actions CI to run the entire Strangler flow locally. | The simulator does not test real SOAP/WCF serialization; `src/LegacyWindows/` maintains the reference WCF contract. |
| **EF Core with `InMemory` / SQL Server fallback** | Requiring local SQL Server for unit tests | `dotnet test` runs in seconds without depending on Docker, while `docker-compose.yml` validates the scenario with real SQL Server. | Subtle concurrency differences between `InMemory` and SQL Server; covered in the Docker environment. |
