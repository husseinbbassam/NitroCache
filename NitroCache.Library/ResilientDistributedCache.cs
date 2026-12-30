using System.Buffers;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.StackExchangeRedis;

namespace NitroCache.Library;

/// <summary>
/// The Redis cache that HybridCache uses as its second level. When Redis fails, a read is a miss and a write is skipped.
/// </summary>
internal sealed class ResilientDistributedCache(RedisCache redis, RedisGate gate) : IBufferDistributedCache
{
    public async Task<byte[]?> GetAsync(string key, CancellationToken token = default)
    {
        byte[]? value = null;
        await gate.TryAsync(async ct => value = await redis.GetAsync(key, ct), token);
        return value;
    }

    public async ValueTask<bool> TryGetAsync(string key, IBufferWriter<byte> destination, CancellationToken token = default)
    {
        var found = false;
        var worked = await gate.TryAsync(
            async ct => found = await ((IBufferDistributedCache)redis).TryGetAsync(key, destination, ct), token);
        return worked && found;
    }

    public Task SetAsync(string key, byte[] value, DistributedCacheEntryOptions options, CancellationToken token = default) =>
        WriteAsync(ct => redis.SetAsync(key, value, options, ct), token);

    public async ValueTask SetAsync(string key, ReadOnlySequence<byte> value, DistributedCacheEntryOptions options, CancellationToken token = default) =>
        await WriteAsync(ct => ((IBufferDistributedCache)redis).SetAsync(key, value, options, ct).AsTask(), token);

    public Task RefreshAsync(string key, CancellationToken token = default) =>
        WriteAsync(ct => redis.RefreshAsync(key, ct), token);

    public Task RemoveAsync(string key, CancellationToken token = default) =>
        WriteAsync(ct => redis.RemoveAsync(key, ct), token);

    // HybridCache only uses the asynchronous methods
    public byte[]? Get(string key) => GetAsync(key).GetAwaiter().GetResult();

    public bool TryGet(string key, IBufferWriter<byte> destination) =>
        TryGetAsync(key, destination).AsTask().GetAwaiter().GetResult();

    public void Set(string key, byte[] value, DistributedCacheEntryOptions options) =>
        SetAsync(key, value, options).GetAwaiter().GetResult();

    public void Set(string key, ReadOnlySequence<byte> value, DistributedCacheEntryOptions options) =>
        SetAsync(key, value, options).AsTask().GetAwaiter().GetResult();

    public void Refresh(string key) => RefreshAsync(key).GetAwaiter().GetResult();

    public void Remove(string key) => RemoveAsync(key).GetAwaiter().GetResult();

    private async Task WriteAsync(Func<CancellationToken, Task> write, CancellationToken token)
    {
        var scope = InvalidationScope.Current;
        if (scope is { LocalOnly: true })
        {
            return;
        }

        if (!await gate.TryAsync(write, token) && scope is not null)
        {
            scope.RedisFailed = true;
        }
    }
}
