using Microsoft.Extensions.Caching.Hybrid;

namespace NitroCache.Library;

/// <summary>
/// <see cref="ICacheService"/> on top of .NET's <see cref="HybridCache"/>.
/// </summary>
internal sealed class HybridCacheService(HybridCache cache, CacheInvalidator invalidator, NitroCacheOptions options) : ICacheService
{
    /// <inheritdoc />
    public Task<T?> GetOrSetAsync<T>(
        string key,
        Func<CancellationToken, Task<T>> factory,
        TimeSpan? expiration = null,
        CancellationToken cancellationToken = default) =>
        GetOrSetWithTagsAsync(key, factory, [], expiration, cancellationToken);

    /// <inheritdoc />
    public async Task<T?> GetOrSetWithTagsAsync<T>(
        string key,
        Func<CancellationToken, Task<T>> factory,
        IEnumerable<string> tags,
        TimeSpan? expiration = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(factory);
        ArgumentNullException.ThrowIfNull(tags);

        var total = expiration ?? options.DefaultExpiration;
        var entryOptions = new HybridCacheEntryOptions
        {
            Expiration = total,
            LocalCacheExpiration = total < options.LocalCacheExpiration ? total : options.LocalCacheExpiration
        };

        // For parallel calls with the same key in this process, HybridCache runs the factory once
        return await cache.GetOrCreateAsync(
            key,
            factory,
            static async (create, token) => await create(token),
            entryOptions,
            tags,
            cancellationToken);
    }

    /// <inheritdoc />
    public Task RemoveAsync(string key, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(key);
        return invalidator.RemoveKeyAsync(key, cancellationToken);
    }

    /// <inheritdoc />
    public Task RemoveByTagAsync(string tag, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tag);
        return invalidator.RemoveTagAsync(tag, cancellationToken);
    }

    /// <inheritdoc />
    public async Task RemoveByTagsAsync(IEnumerable<string> tags, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(tags);
        foreach (var tag in tags.Distinct())
        {
            await RemoveByTagAsync(tag, cancellationToken);
        }
    }

    /// <inheritdoc />
    public async Task<T?> RefreshAsync<T>(
        string key,
        Func<CancellationToken, Task<T>> factory,
        TimeSpan? expiration = null,
        CancellationToken cancellationToken = default)
    {
        await RemoveAsync(key, cancellationToken);
        return await GetOrSetAsync(key, factory, expiration, cancellationToken);
    }
}
