# NitroCache

[![CI](https://github.com/husseinbbassam/NitroCache/actions/workflows/ci.yml/badge.svg)](https://github.com/husseinbbassam/NitroCache/actions/workflows/ci.yml)

A small layer on top of .NET's own [`HybridCache`](https://learn.microsoft.com/aspnet/core/performance/caching/hybrid),
for applications that run on several servers with a shared Redis.

`HybridCache` already keeps entries in memory and in Redis, runs the factory once for parallel requests on one server,
and supports tags. If you run one server, use it directly: you do not need this project. NitroCache adds three things:

| Problem | What NitroCache does |
|---|---|
| Invalidating an entry or a tag does not clear the memory of the other servers. | Sends the invalidation to all servers with Redis pub/sub. |
| When Redis is down, requests wait for its timeouts. | Waits 1 second at most per call. After repeated failures it skips Redis for 5 seconds and works from memory. |
| An invalidation during a Redis outage is lost for the other servers. | Keeps it and sends it when Redis answers again. |

There is also a lock shared by all servers (`IDistributedLock`), built on [RedLock.net](https://github.com/samcook/RedLock.net).

This is a learning project. It is not published on NuGet and has not been used in production.

## Use it

```csharp
builder.Services.AddNitroCache(cache => cache
    .WithRedis("127.0.0.1:6379")
    .WithKeyPrefix("shop:")                                  // different for every application on the same Redis
    .WithDefaultExpiration(TimeSpan.FromMinutes(5))          // in Redis
    .WithLocalCacheExpiration(TimeSpan.FromMinutes(1)));     // in memory
```

```csharp
public class Products(ICacheService cache, Database database)
{
    public Task<Product?> GetAsync(int id) => cache.GetOrSetWithTagsAsync(
        $"product:{id}",
        token => database.GetProductAsync(id, token),
        tags: ["products", $"product:{id}"]);

    // Clears every entry with this tag, on every server
    public Task InvalidateAllAsync() => cache.RemoveByTagAsync("products");
}
```

## Run the example

`NitroCache.Api` is a product catalogue with a slow, simulated database. You need the .NET 10 SDK and Docker.

```bash
docker compose up -d
dotnet run --project NitroCache.Api

curl http://localhost:5040/api/products/1                       # slow: from the "database"
curl http://localhost:5040/api/products/1                       # fast: from memory
curl -X DELETE http://localhost:5040/api/products/1/cache       # invalidate
```

To see the point of the project, start a second instance, read the same product on both, and delete it on one of them:

```bash
dotnet run --project NitroCache.Api --no-launch-profile --urls http://localhost:5041
```

## Tests

```bash
dotnet test                                      # all, needs Docker
dotnet test --filter "Category!=Docker"          # without Redis
```

The tests use two cache instances and a real Redis in Docker. One of them freezes Redis in the middle and checks that
reads stay fast, and that the other instance gets the invalidation afterwards.

## Measurements

Reading one cached entry of about 10 KB, on an i7-12700F with .NET 10 and Redis in Docker Desktop on the same machine.
This is a short run with only a few measurements, so read the numbers as orders of magnitude:

| | Time | Allocated |
|---|---:|---:|
| `IMemoryCache` directly | 0.03 µs | 0 KB |
| NitroCache, entry in memory | 2 µs | 20 KB |
| Redis | 440 µs | 52 KB |

A memory hit is slower than a plain `IMemoryCache` because `HybridCache` creates a new object for every read, so that
callers cannot change each other's data. Run it yourself with
`dotnet run -c Release --project NitroCache.Benchmarks -- --filter "*" --job short`.

## Limits

- Other servers get an invalidation a moment later, not at the same instant.
- Pub/sub messages are not stored. A server that is disconnected from Redis while *another* server invalidates something
  misses it, and can return the old value until the entry expires.
- Invalidations that wait for Redis are kept in memory. They are lost if that server stops first.
- Tag invalidation compares times from different servers, so their clocks should be in sync.
- The factory runs once per server, not once overall. Use the lock if that matters.
- The lock uses a single Redis server and is lost if that server fails. Do not use it to protect data.
- `WithLocalCache(megabytes)` limits the application's shared `IMemoryCache`. All other code that uses it must then give
  its entries a size.

## License

[MIT](LICENSE)
