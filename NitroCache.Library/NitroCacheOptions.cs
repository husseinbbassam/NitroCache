namespace NitroCache.Library;

/// <summary>
/// Configuration options for NitroCache.
/// </summary>
/// <remarks>
/// All properties have sensible defaults so the cache works out-of-the-box for local
/// development. Use <see cref="NitroCacheBuilder"/> for a fluent, discoverable setup.
/// </remarks>
public class NitroCacheOptions
{
    /// <summary>
    /// Redis connection string used for L2 (distributed) caching.
    /// Defaults to <c>"localhost:6379"</c>.
    /// </summary>
    public string RedisConnectionString { get; set; } = "localhost:6379";

    /// <summary>
    /// Default expiration applied to every cache entry.
    /// Defaults to 5 minutes.
    /// </summary>
    public TimeSpan DefaultExpiration { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Expiration for L1 (in-process memory) cache entries.
    /// Must be less than or equal to <see cref="DefaultExpiration"/>.
    /// Defaults to 1 minute.
    /// </summary>
    public TimeSpan LocalCacheExpiration { get; set; } = TimeSpan.FromMinutes(1);

    /// <summary>
    /// How long to wait for an answer from Redis before a call counts as failed. Defaults to 1 second.
    /// It replaces <c>asyncTimeout</c> and <c>syncTimeout</c> in <see cref="RedisConnectionString"/>.
    /// <c>connectTimeout</c> is not changed, because connecting can take longer and happens in the background.
    /// </summary>
    public TimeSpan RedisTimeout { get; set; } = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Start of every key in Redis. Applications that share a Redis need different prefixes,
    /// instances of the same application need the same one. Defaults to <c>"NitroCache:"</c>.
    /// </summary>
    public string KeyPrefix { get; set; } = "NitroCache:";

    /// <summary>
    /// Maximum size of the in-memory cache in megabytes, or null for no limit (the default).
    /// This sets the limit of the application's shared <c>IMemoryCache</c>, so with a limit
    /// all other code that uses <c>IMemoryCache</c> must give its entries a size too.
    /// </summary>
    public int? MaximumLocalCacheSizeMB { get; set; }

    /// <summary>
    /// Validates the current options and throws if any value is invalid.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// Thrown when <see cref="RedisConnectionString"/> is null or whitespace, or when
    /// <see cref="LocalCacheExpiration"/> exceeds <see cref="DefaultExpiration"/>.
    /// </exception>
    internal void Validate()
    {
        if (string.IsNullOrWhiteSpace(RedisConnectionString))
            throw new InvalidOperationException(
                "NitroCache: RedisConnectionString must be provided. " +
                "Call WithRedis(\"host:port\") on the builder or set options.RedisConnectionString.");

        if (DefaultExpiration <= TimeSpan.Zero || LocalCacheExpiration <= TimeSpan.Zero || RedisTimeout <= TimeSpan.Zero)
            throw new InvalidOperationException("NitroCache: expirations and the Redis timeout must be positive.");

        if (LocalCacheExpiration > DefaultExpiration)
            throw new InvalidOperationException(
                $"NitroCache: LocalCacheExpiration ({LocalCacheExpiration}) must not exceed " +
                $"DefaultExpiration ({DefaultExpiration}).");
    }
}
