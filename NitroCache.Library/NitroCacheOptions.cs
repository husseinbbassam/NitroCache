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
    /// Maximum size for the L1 in-memory cache in megabytes.
    /// Defaults to 512 MB.
    /// </summary>
    public int MaximumLocalCacheSizeMB { get; set; } = 512;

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

        if (LocalCacheExpiration > DefaultExpiration)
            throw new InvalidOperationException(
                $"NitroCache: LocalCacheExpiration ({LocalCacheExpiration}) must not exceed " +
                $"DefaultExpiration ({DefaultExpiration}).");
    }
}
