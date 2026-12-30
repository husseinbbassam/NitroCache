# NitroCache.Library

A small layer on top of .NET's `HybridCache`, for applications that run on several servers with a shared Redis:

- Invalidating a key or a tag also clears the memory of the other servers.
- While Redis is down, requests are answered from memory instead of waiting for timeouts.
- Invalidations made during an outage are sent when Redis answers again.

```csharp
builder.Services.AddNitroCache(cache => cache.WithRedis("127.0.0.1:6379").WithKeyPrefix("shop:"));
```

```csharp
var product = await cache.GetOrSetWithTagsAsync(
    "product:1", token => LoadAsync(1, token), tags: ["products"]);

await cache.RemoveByTagAsync("products");
```

The [project README](https://github.com/husseinbbassam/NitroCache#readme) lists all limits.
