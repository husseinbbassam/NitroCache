using System.Text.Json;
using BenchmarkDotNet.Attributes;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using NitroCache.Library;

namespace NitroCache.Benchmarks;

/// <summary>
/// Reads one entry of about 10 KB that is already cached. Needs a Redis on 127.0.0.1:6379.
/// </summary>
[MemoryDiagnoser]
public class CachingBenchmarks
{
    private const string Key = "benchmark";

    private readonly Item _item = new(1, "Benchmark item", new string('x', 10_000));
    private ServiceProvider _services = null!;
    private IMemoryCache _memory = null!;
    private IDistributedCache _redis = null!;
    private ICacheService _nitroCache = null!;

    [GlobalSetup]
    public async Task SetupAsync()
    {
        _services = new ServiceCollection()
            .AddLogging()
            .AddNitroCache(cache => cache
                .WithRedis("127.0.0.1:6379")
                .WithKeyPrefix("NitroCache.Benchmarks:")
                .WithDefaultExpiration(TimeSpan.FromHours(1))
                .WithLocalCacheExpiration(TimeSpan.FromHours(1)))
            .BuildServiceProvider();
        _memory = _services.GetRequiredService<IMemoryCache>();
        _redis = _services.GetRequiredService<IDistributedCache>();
        _nitroCache = _services.GetRequiredService<ICacheService>();

        _memory.Set("memory", _item);
        await _redis.SetStringAsync("redis", JsonSerializer.Serialize(_item));
        await NitroCache_MemoryHit();

        // The cache hides Redis failures, so make sure that Redis is really measured
        if (await Redis() is null)
        {
            throw new InvalidOperationException("Start Redis first: docker compose up -d");
        }
    }

    [GlobalCleanup]
    public void Cleanup() => _services.Dispose();

    [Benchmark(Baseline = true)]
    public Item? MemoryCache() => _memory.Get<Item>("memory");

    [Benchmark]
    public Task<Item?> NitroCache_MemoryHit() => _nitroCache.GetOrSetAsync(Key, _ => Task.FromResult(_item));

    [Benchmark]
    public async Task<Item?> Redis()
    {
        var json = await _redis.GetStringAsync("redis");
        return json is null ? null : JsonSerializer.Deserialize<Item>(json);
    }

    public sealed record Item(int Id, string Name, string Text);
}
