> **Historical note.** This file describes the first version of the project (January 2026, .NET 9). Tag invalidation,
> Redis failures and the settings work differently now, and claims such as "production ready" were never tested. The
> [README](README.md) describes the current state.

# NitroCache Architecture

```
┌─────────────────────────────────────────────────────────────────────┐
│                        CLIENT APPLICATIONS                           │
│                     (Web, Mobile, Desktop, etc.)                    │
└─────────────────────────────────────────────────────────────────────┘
                                    │
                                    │ HTTP/HTTPS
                                    ▼
┌─────────────────────────────────────────────────────────────────────┐
│                      NitroCache.Api (ASP.NET)                       │
│  ┌──────────────────────────────────────────────────────────────┐  │
│  │  API Endpoints (Program.cs)                                   │  │
│  │  • GET  /api/products                                         │  │
│  │  • GET  /api/products/{id}                                    │  │
│  │  • GET  /api/products/category/{category}                     │  │
│  │  • DELETE /api/products/{id}/cache                            │  │
│  │  • DELETE /api/products/cache                                 │  │
│  │  • GET  /health                                               │  │
│  └──────────────────────────────────────────────────────────────┘  │
│                                    │                                 │
│                                    ▼                                 │
│  ┌──────────────────────────────────────────────────────────────┐  │
│  │  ProductService                                               │  │
│  │  • GetProductByIdAsync()                                      │  │
│  │  • GetAllProductsAsync()                                      │  │
│  │  • GetProductsByCategoryAsync()                               │  │
│  │  • InvalidateProductCacheAsync()                              │  │
│  └──────────────────────────────────────────────────────────────┘  │
│                                    │                                 │
│                                    ▼                                 │
│  ┌──────────────────────────────────────────────────────────────┐  │
│  │  MockDatabase                                                 │  │
│  │  • 100 Products                                               │  │
│  │  • 5 Categories                                               │  │
│  │  • Simulated Latency: 100-800ms                               │  │
│  └──────────────────────────────────────────────────────────────┘  │
└─────────────────────────────────────────────────────────────────────┘
                                    │
                     ┌──────────────┴──────────────┐
                     │                             │
                     ▼                             ▼
┌──────────────────────────────────┐  ┌──────────────────────────────┐
│    NitroCache.Library            │  │    NitroCache.Library        │
│                                  │  │                              │
│  ┌────────────────────────────┐ │  │  ┌────────────────────────┐ │
│  │   ICacheService            │ │  │  │  IDistributedLock      │ │
│  │                            │ │  │  │                        │ │
│  │  • GetOrSetAsync<T>()      │ │  │  │  • ExecuteWithLockAsync│ │
│  │  • RemoveAsync()           │ │  │  │                        │ │
│  │  • RefreshAsync<T>()       │ │  │  └────────────────────────┘ │
│  └────────────────────────────┘ │  │              │               │
│              │                   │  │              ▼               │
│              ▼                   │  │  ┌────────────────────────┐ │
│  ┌────────────────────────────┐ │  │  │  RedisDistributedLock  │ │
│  │   HybridCacheService       │ │  │  │                        │ │
│  │                            │ │  │  │  • RedLock.net         │ │
│  │  • HybridCache (L1/L2)     │ │  │  │  • Multi-instance safe │ │
│  │  • Stampede Protection     │ │  │  └────────────────────────┘ │
│  └────────────────────────────┘ │  └──────────────────────────────┘
│              │                   │
│              ▼                   │
│  ┌────────────────────────────┐ │
│  │ Microsoft.Extensions       │ │
│  │   .Caching.Hybrid          │ │
│  │                            │ │
│  │  ┌──────────────────────┐  │ │
│  │  │  L1: In-Memory       │  │ │
│  │  │  • < 1ms access      │  │ │
│  │  │  • Per-instance      │  │ │
│  │  │  • 1-min TTL         │  │ │
│  │  └──────────────────────┘  │ │
│  │            │                │ │
│  │            ▼                │ │
│  │  ┌──────────────────────┐  │ │
│  │  │  L2: Redis           │  │ │
│  │  │  • 1-5ms access      │  │ │
│  │  │  • Distributed       │  │ │
│  │  │  • 2-5min TTL        │  │ │
│  │  └──────────────────────┘  │ │
│  └────────────────────────────┘ │
└──────────────────────────────────┘
                 │
                 ▼
┌──────────────────────────────────┐
│         Redis Server             │
│       (localhost:6379)           │
│                                  │
│  • Key-Value Store               │
│  • Pub/Sub Support               │
│  • Persistence                   │
│  • StackExchange.Redis Client    │
└──────────────────────────────────┘


┌─────────────────────────────────────────────────────────────────────┐
│                    REQUEST FLOW WITH CACHING                         │
└─────────────────────────────────────────────────────────────────────┘

Request → API Endpoint → ProductService
                            │
                            ▼
                    GetOrSetAsync(key, factory)
                            │
                            ▼
                    ┌───────────────┐
                    │ Check L1      │
                    │ (In-Memory)   │
                    └───────────────┘
                            │
                ┌───────────┴───────────┐
                │                       │
            Found ✓                 Not Found ✗
                │                       │
            Return                      ▼
            (< 1ms)             ┌───────────────┐
                                │ Check L2      │
                                │ (Redis)       │
                                └───────────────┘
                                        │
                            ┌───────────┴───────────┐
                            │                       │
                        Found ✓                 Not Found ✗
                            │                       │
                    Store in L1                     ▼
                            │               ┌──────────────────┐
                        Return              │ LOCK & Execute   │
                        (1-5ms)             │ Factory Function │
                                            │ (Database Query) │
                                            └──────────────────┘
                                                    │
                                                    ▼
                                            Store in L2 & L1
                                                    │
                                                    ▼
                                                Return
                                            (100-800ms first time)


┌─────────────────────────────────────────────────────────────────────┐
│                      CACHE STAMPEDE PROTECTION                       │
└─────────────────────────────────────────────────────────────────────┘

Scenario: 1000 simultaneous requests for expired cache key

Traditional Approach (❌ BAD):
┌─────────┐  ┌─────────┐  ┌─────────┐         ┌─────────┐
│Request 1│  │Request 2│  │Request 3│  . . .  │Request 1K│
└────┬────┘  └────┬────┘  └────┬────┘         └────┬─────┘
     │            │            │                     │
     └────────────┴────────────┴─────────────────────┘
                           │
                           ▼
                    ┌────────────┐
                    │ Database   │ ← 1000 queries! 💥
                    └────────────┘

NitroCache Approach (✅ GOOD):
┌─────────┐  ┌─────────┐  ┌─────────┐         ┌─────────┐
│Request 1│  │Request 2│  │Request 3│  . . .  │Request 1K│
└────┬────┘  └────┬────┘  └────┬────┘         └────┬─────┘
     │            │            │                     │
     └────────────┴────────────┴─────────────────────┘
                           │
                           ▼
              ┌──────────────────────────┐
              │ HybridCache Lock Manager │
              └──────────────────────────┘
                           │
              ┌────────────┴────────────┐
              │                         │
        Request 1                  Wait & Get Result
     (Does Query)              (Requests 2-1000)
              │                         │
              ▼                         │
        ┌────────────┐                 │
        │ Database   │ ← Only 1 query! ✅
        └────────────┘                 │
              │                         │
              └────────────┬────────────┘
                           │
                           ▼
                    Return to All


┌─────────────────────────────────────────────────────────────────────┐
│                    BENCHMARKS COMPARISON                             │
└─────────────────────────────────────────────────────────────────────┘

Method                  Mean        Ratio   Description
────────────────────────────────────────────────────────────────────────
HybridCacheWarmL1      0.5 ms      1.0x    L1 hit (fastest)
HybridCache            2.0 ms      4.0x    L2 hit + L1 store
RedisOnlyCache         4.0 ms      8.0x    L2 hit only
NoCache (Baseline)    10.0 ms     20.0x    Database query

Speedup: Up to 20x faster with warm cache!
