namespace NitroCache.Library;

/// <summary>
/// Fluent builder for configuring NitroCache options.
/// Provides a readable, discoverable API for setting up the cache.
/// </summary>
/// <example>
/// <code>
/// builder.Services.AddNitroCache(options =>
///     options.WithRedis("localhost:6379")
///            .WithDefaultExpiration(TimeSpan.FromMinutes(10))
///            .WithLocalCache(512));
/// </code>
/// </example>
public sealed class NitroCacheBuilder
{
    internal NitroCacheOptions Options { get; } = new();

    /// <summary>
    /// Configures the Redis connection string for L2 (distributed) caching.
    /// </summary>
    /// <param name="connectionString">The StackExchange.Redis connection string (e.g. "localhost:6379").</param>
    /// <returns>This builder instance for chaining.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="connectionString"/> is null or whitespace.</exception>
    public NitroCacheBuilder WithRedis(string connectionString)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
            throw new ArgumentException("Redis connection string cannot be null or empty.", nameof(connectionString));

        Options.RedisConnectionString = connectionString;
        return this;
    }

    /// <summary>
    /// Sets the default L2 (Redis) cache entry expiration.
    /// </summary>
    /// <param name="expiration">How long entries live in Redis before being evicted.</param>
    /// <returns>This builder instance for chaining.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="expiration"/> is not positive.</exception>
    public NitroCacheBuilder WithDefaultExpiration(TimeSpan expiration)
    {
        if (expiration <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(expiration), "Expiration must be a positive time span.");

        Options.DefaultExpiration = expiration;
        return this;
    }

    /// <summary>
    /// Sets the maximum size of the in-memory cache in megabytes. There is no limit by default.
    /// See <see cref="NitroCacheOptions.MaximumLocalCacheSizeMB"/> for the effect on other code.
    /// </summary>
    /// <param name="sizeMB">Maximum L1 cache size in MB.</param>
    /// <returns>This builder instance for chaining.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="sizeMB"/> is not positive.</exception>
    public NitroCacheBuilder WithLocalCache(int sizeMB)
    {
        if (sizeMB <= 0)
            throw new ArgumentOutOfRangeException(nameof(sizeMB), "Cache size must be a positive number of megabytes.");

        Options.MaximumLocalCacheSizeMB = sizeMB;
        return this;
    }

    /// <summary>
    /// Sets the L1 (in-memory) cache entry expiration.
    /// Defaults to 1 minute when not specified.
    /// </summary>
    /// <param name="expiration">How long entries live in the in-process memory cache.</param>
    /// <returns>This builder instance for chaining.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="expiration"/> is not positive.</exception>
    public NitroCacheBuilder WithLocalCacheExpiration(TimeSpan expiration)
    {
        if (expiration <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(expiration), "Expiration must be a positive time span.");

        Options.LocalCacheExpiration = expiration;
        return this;
    }

    /// <summary>
    /// Sets the start of every key in Redis. Applications that share a Redis need different prefixes.
    /// </summary>
    /// <param name="prefix">For example "shop:".</param>
    /// <returns>This builder instance for chaining.</returns>
    public NitroCacheBuilder WithKeyPrefix(string prefix)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(prefix);

        Options.KeyPrefix = prefix;
        return this;
    }
}
