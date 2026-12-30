# API Aggregator (.NET 10)

An extensible ASP.NET Core Web API service that fetches data from multiple external APIs in parallel, normalizes the responses into a unified schema, supports filtering and sorting, optimizes repeated requests with in-memory caching, handles transient failures with Polly v8 resilience and stale-cache fallback, tracks thread-safe per-API performance statistics, secures endpoints with JWT Bearer authentication, and monitors performance anomalies via a background service.

---

## Architecture

The solution follows **pragmatic Clean Architecture (Ports & Adapters)** and **SOLID** principles with compiler-enforced dependency direction:

```text
ApiAggregator (Web API Host — Controllers, JWT Auth, Middleware, Program.cs)
     │                        │
     ▼                        ▼
ApiAggregator.Core ◄──── ApiAggregator.Infrastructure (External Integrations & Monitor)
```

| Project | Responsibility | Dependencies |
| :--- | :--- | :--- |
| **`ApiAggregator.Core`** | Unified models (`AggregatedItem`, `AggregationQuery`, `AggregationResponse`, `ApiStatisticsDto`), ports (`IExternalApiProvider`, `IAggregationService`, `IStatisticsService`), parallel orchestration (`AggregationService`), and thread-safe metrics (`InMemoryStatisticsService`). | Abstractions only (zero ASP.NET Core, `HttpClient`, or Polly dependencies) |
| **`ApiAggregator.Infrastructure`** | External API adapters (`GitHub`, `HackerNews`, `Wikipedia`), `internal` upstream DTOs (Anti-Corruption Layer), strongly-typed options, typed `HttpClient` setup, Polly v8 resilience policies, and `PerformanceAnomalyMonitorService` (`BackgroundService`). | `ApiAggregator.Core` |
| **`ApiAggregator`** | Thin HTTP layer (`AuthController`, `AggregationController`, `StatisticsController`), JWT Bearer auth (`JwtTokenService`, OpenAPI Bearer transformer), global RFC 7807 `ProblemDetails` exception handler (`GlobalExceptionHandler`), OpenAPI + Scalar docs, and DI composition root (`Program.cs`). | `ApiAggregator.Core`, `ApiAggregator.Infrastructure` |
| **`ApiAggregator.Tests`** | xUnit unit test suite covering parallel execution, filtering/sorting, caching, stale/partial fallback, provider adapters, multi-threaded statistics concurrency, JWT token issuance/validation, and performance anomaly detection. | `Core`, `Infrastructure`, `ApiAggregator` |

> **Architectural note:** Because this is a stateless HTTP integration/orchestration service with no database or complex domain invariants, DDD aggregates/repositories and CQRS/MediatR were intentionally omitted to avoid unnecessary complexity.

---

## Integrated External APIs

All three providers work out of the box with **zero API keys required**, share a common keyword query, and normalize their scores into a `0–100` `relevanceScore` scale for fair cross-provider sorting:

| Provider | Category | Endpoint | Relevance Normalization |
| :--- | :--- | :--- | :--- |
| **GitHub** | `repositories` | `https://api.github.com/search/repositories` | Logarithmic scale on `stargazers_count` (supports optional Bearer token for higher rate limits) |
| **Hacker News (Algolia)** | `news` | `https://hn.algolia.com/api/v1/search` | Logarithmic scale on story `points` |
| **Wikipedia (MediaWiki)** | `knowledge` | `https://en.wikipedia.org/w/api.php` | Rank-based relevance score; strips HTML tags and decodes HTML entities from snippets |

---

## Adding a New External API Provider (Extensibility)

`AggregationService` injects `IEnumerable<IExternalApiProvider>` (Open/Closed Principle). Adding a new external API requires **zero changes** to `ApiAggregator.Core` or any controller:

1. Create an adapter under `ApiAggregator.Infrastructure/Integrations/<NewProvider>/` implementing `IExternalApiProvider`:
   ```csharp
   public sealed class StackOverflowApiProvider(HttpClient httpClient) : IExternalApiProvider
   {
       public string Name => "StackOverflow";
       public string Category => "qa";

       public async Task<IReadOnlyList<AggregatedItem>> FetchAsync(
           string query, int maxResults, CancellationToken cancellationToken = default)
       {
           // Fetch upstream JSON and map to AggregatedItem
       }
   }
   ```
2. Register its typed `HttpClient` and resilience policy in `ApiAggregator.Infrastructure/DependencyInjection.cs`:
   ```csharp
   services.AddHttpClient<StackOverflowApiProvider>(client =>
       {
           client.BaseAddress = new Uri(options.StackOverflow.BaseUrl);
       })
       .AddResiliencePolicy(options.Resilience);

   services.AddTransient<IExternalApiProvider>(sp => sp.GetRequiredService<StackOverflowApiProvider>());
   ```

---

## Getting Started

### Prerequisites
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) (`10.0.x`)

### Run Locally
```bash
dotnet restore ApiAggregator.sln
dotnet run --project ApiAggregator/ApiAggregator.csproj --launch-profile http
```

- **Base URL (HTTP):** `http://localhost:5145`
- **Base URL (HTTPS):** `https://localhost:7283`
- **Interactive API Docs (Scalar UI, Development):** `http://localhost:5145/scalar/v1`
- **OpenAPI JSON Spec:** `http://localhost:5145/openapi/v1.json`
- **Ready-to-run HTTP requests (including JWT login):** `ApiAggregator/ApiAggregator.http`

### Configuration (`ApiAggregator/appsettings.json`)
```json
{
  "Jwt": {
    "Issuer": "ApiAggregator",
    "Audience": "ApiAggregatorClients",
    "SigningKey": "DevOnly-SuperSecret-ApiAggregator-Jwt-Key-ChangeInProd-2026!",
    "ExpirationMinutes": 60,
    "DemoUsername": "admin",
    "DemoPassword": "password123"
  },
  "AggregationCache": {
    "FreshCacheDurationSeconds": 120,
    "StaleFallbackCacheDurationSeconds": 1800
  },
  "PerformanceAnomalyMonitor": {
    "CheckIntervalSeconds": 60,
    "WindowMinutes": 5,
    "ThresholdMultiplier": 1.5,
    "MinimumRequests": 3
  },
  "ExternalApis": {
    "GitHub": {
      "BaseUrl": "https://api.github.com/",
      "UserAgent": "ApiAggregator/1.0",
      "ApiToken": ""
    },
    "HackerNews": {
      "BaseUrl": "https://hn.algolia.com/api/v1/"
    },
    "Wikipedia": {
      "BaseUrl": "https://en.wikipedia.org/",
      "UserAgent": "ApiAggregator/1.0 (https://github.com/api-aggregator)"
    },
    "Resilience": {
      "MaxRetryAttempts": 2,
      "RetryDelayMs": 300,
      "AttemptTimeoutSeconds": 5,
      "TotalRequestTimeoutSeconds": 12
    }
  }
}
```

> **Secrets & Optional GitHub Token:** For non-development environments, override `Jwt:SigningKey`, demo credentials, or add a GitHub Personal Access Token (to raise unauthenticated search rate limits) via user secrets or environment variables:
> ```bash
> dotnet user-secrets --project ApiAggregator set "Jwt:SigningKey" "<YOUR_32_PLUS_CHAR_SECRET>"
> dotnet user-secrets --project ApiAggregator set "ExternalApis:GitHub:ApiToken" "<YOUR_GITHUB_PAT>"
> ```

---

## API Endpoints

All aggregation and statistics endpoints require a valid **JWT Bearer token** (`Authorization: Bearer <token>`). Obtain a token first from `POST /api/auth/token` (or paste it into Scalar UI's Bearer auth panel at `/scalar/v1`).

### 1. `POST /api/auth/token` *(Anonymous)*
Authenticates using configured credentials and issues a signed HMAC-SHA256 JWT Bearer token.

#### Sample Request
```http
POST /api/auth/token
Content-Type: application/json

{
  "username": "admin",
  "password": "password123"
}
```

#### Sample Response (`200 OK`)
```json
{
  "accessToken": "eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9...",
  "tokenType": "Bearer",
  "expiresAt": "2026-12-30T13:50:00+00:00"
}
```

Invalid credentials return `401 Unauthorized` with an RFC 7807 `ProblemDetails` payload.

---

### 2. `GET /api/aggregation` *(Requires Bearer Token)*
Fetches data from all matching external APIs in parallel (`Task.WhenAll`), applies filtering and sorting, and returns unified results along with per-provider execution status.

#### Query Parameters

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `query` | `string` | `"dotnet"` | Search keyword forwarded to external providers (cannot be empty/whitespace). |
| `category` | `string?` | `null` | Filter by category (`repositories`, `news`, `knowledge`). Pre-filters providers to avoid unnecessary HTTP calls. |
| `source` | `string?` | `null` | Filter by provider name (`GitHub`, `HackerNews`, `Wikipedia`). Pre-filters providers to avoid unnecessary HTTP calls. |
| `fromDate` | `DateTimeOffset?` | `null` | Inclusive lower bound on `publishedAt` (ISO-8601). |
| `toDate` | `DateTimeOffset?` | `null` | Inclusive upper bound on `publishedAt` (ISO-8601). Must be `>= fromDate`. |
| `sortBy` | `enum` | `Relevance` | Sort field: `Relevance`, `Date`, or `Title`. |
| `sortOrder` | `enum` | `Descending` | Sort direction: `Descending` or `Ascending`. |
| `limitPerProvider` | `int` | `10` | Max items requested per provider (clamped to `1–50`). |

#### Sample Request
```http
GET /api/aggregation?query=dotnet&sortBy=Relevance&sortOrder=Descending&limitPerProvider=2
Authorization: Bearer <accessToken>
```

#### Sample Response (`200 OK`)
```json
{
  "query": "dotnet",
  "totalCount": 6,
  "generatedAt": "2026-12-30T11:20:13.6655485+00:00",
  "providers": [
    {
      "providerName": "GitHub",
      "category": "repositories",
      "status": "Success",
      "itemCount": 2,
      "elapsedMs": 820,
      "errorMessage": null
    },
    {
      "providerName": "HackerNews",
      "category": "news",
      "status": "Success",
      "itemCount": 2,
      "elapsedMs": 640,
      "errorMessage": null
    },
    {
      "providerName": "Wikipedia",
      "category": "knowledge",
      "status": "Success",
      "itemCount": 2,
      "elapsedMs": 410,
      "errorMessage": null
    }
  ],
  "items": [
    {
      "id": "wiki:45400268",
      "source": "Wikipedia",
      "category": "knowledge",
      "title": ".NET",
      "summary": "The .NET platform is a free, cross-platform, open-source developer platform...",
      "url": "https://en.wikipedia.org/wiki/.NET",
      "publishedAt": "2026-12-16T19:47:41+00:00",
      "relevanceScore": 100,
      "metadata": {
        "wordCount": "3110"
      }
    },
    {
      "id": "github:161012019",
      "source": "GitHub",
      "category": "repositories",
      "title": "dotnet/runtime",
      "summary": ".NET is a cross-platform runtime for cloud, mobile, desktop, and IoT apps.",
      "url": "https://github.com/dotnet/runtime",
      "publishedAt": "2026-12-27T16:29:23+00:00",
      "relevanceScore": 84.12,
      "metadata": {
        "stars": "16000",
        "language": "C#"
      }
    }
  ]
}
```

#### Sample Validation Error (`400 Bad Request` — RFC 7807 `ProblemDetails`)
```json
{
  "title": "Invalid request parameter",
  "status": 400,
  "detail": "fromDate cannot be later than toDate.",
  "instance": "/api/aggregation"
}
```

---

### 3. `GET /api/statistics` *(Requires Bearer Token)*
Returns thread-safe in-memory request metrics for every external API called, grouped into latency buckets (`< 100ms`, `100–200ms`, `> 200ms`). Cache hits are excluded so external API latency averages remain accurate.

#### Sample Request
```http
GET /api/statistics
Authorization: Bearer <accessToken>
```

#### Sample Response (`200 OK`)
```json
{
  "generatedAt": "2026-12-30T11:25:08.1434458+00:00",
  "statistics": [
    {
      "apiName": "GitHub",
      "totalRequests": 4,
      "averageResponseTimeMs": 412.5,
      "performanceBuckets": {
        "fastUnder100Ms": 0,
        "average100To200Ms": 1,
        "slowOver200Ms": 3
      }
    },
    {
      "apiName": "HackerNews",
      "totalRequests": 4,
      "averageResponseTimeMs": 185.25,
      "performanceBuckets": {
        "fastUnder100Ms": 1,
        "average100To200Ms": 2,
        "slowOver200Ms": 1
      }
    },
    {
      "apiName": "Wikipedia",
      "totalRequests": 4,
      "averageResponseTimeMs": 142.0,
      "performanceBuckets": {
        "fastUnder100Ms": 2,
        "average100To200Ms": 1,
        "slowOver200Ms": 1
      }
    }
  ]
}
```

---

## Key Technical Design Highlights

- **Resilience (`Microsoft.Extensions.Http.Resilience` / Polly v8):** Each provider gets its own dedicated typed `HttpClient` and standard resilience pipeline (exponential backoff retries with jitter on transient errors `5xx`/`408`/`429`/network failures, per-attempt timeout, circuit breaker, and total request timeout).
- **Two-Tier Caching & Fallback:** Successful provider responses are stored in both a **fresh cache** (default 2 min, returning `Cached` in `0ms`) and a **stale fallback cache** (default 30 min). If an upstream API fails after retries, `AggregationService` serves stale cached items (`FallbackStaleCache`) or gracefully degrades with partial results (`Failed`) without failing healthy providers.
- **Thread-Safe Statistics:** `InMemoryStatisticsService` uses a `ConcurrentDictionary<string, ApiMetricsState>` with per-API `System.Threading.Lock` striping so writes and snapshot reads are atomic (no torn snapshots) without cross-API lock contention, while pruning old rolling samples to prevent unbounded memory growth.
- **Performance Anomaly Monitoring (`BackgroundService`):** `PerformanceAnomalyMonitorService` runs on a `PeriodicTimer` (every 60s by default) and compares each API's rolling 5-minute average latency against its overall historical average. When the recent average exceeds the overall average by more than **50%** (`ThresholdMultiplier = 1.5`), a structured warning is logged.
- **JWT Bearer Security:** Validates issuer, audience, lifetime, and HMAC-SHA256 signing key, uses constant-time credential comparison (`CryptographicOperations.FixedTimeEquals`), and exposes the Bearer scheme in OpenAPI/Scalar.
- **Cooperative Cancellation:** `CancellationToken` flows from ASP.NET Core (`HttpContext.RequestAborted`) down to every outbound `HttpClient` call; client cancellations return `499 Client Closed Request` instead of being logged as `500` errors.

---

## Running Unit Tests

```bash
dotnet test ApiAggregator.sln
```

The xUnit test suite (`ApiAggregator.Tests` — 27 tests) covers:
- True parallel fan-out across providers (`TaskCompletionSource` barrier without `Task.Delay`)
- Filtering by `category`, `source`, and date range (plus provider pre-filtering)
- Sorting across all fields (`Relevance`, `Date`, `Title`) and directions (`Ascending`, `Descending`)
- Fresh caching (confirming duplicate upstream calls and duplicate statistics are avoided)
- Partial failure isolation and stale-cache fallback (`FallbackStaleCache`)
- Input validation and cooperative `CancellationToken` propagation
- Provider JSON mapping, fallback URLs, HTML snippet sanitization, and HTTP `503` handling via `StubHttpMessageHandler`
- Bucket boundary classification (`<100ms`, `100–200ms`, `>200ms`), rolling time window via `FakeTimeProvider`, and a 20,000-write multi-threaded concurrency stress test with concurrent snapshot readers
- Performance anomaly detection thresholds (warning logged when 5-min average > 50% above overall average; silent when within threshold or below minimum request count)
- JWT issuance, cryptographic signature/claims verification, and rejection of invalid credentials

---

## Production Scaling Considerations

- **Distributed Caching & Stampede Protection:** Replace `IMemoryCache` with `.NET HybridCache` + Redis when scaling horizontally across multiple instances to share cache entries and prevent cache stampedes on cold keys.
- **Observability:** Export request latency histograms and error counters via OpenTelemetry (Prometheus/Grafana) for multi-instance aggregation.
- **Identity Provider:** Replace the demo credential check in `JwtTokenService` with an external OIDC/OAuth 2.0 identity provider (e.g., Microsoft Entra ID, Auth0, Keycloak) using asymmetric RS256/ES256 keys.
