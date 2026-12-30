using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Caching.StackExchangeRedis;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace NitroCache.Library;

/// <summary>
/// Extension methods for configuring NitroCache services
/// </summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Adds NitroCache services using the fluent <see cref="NitroCacheBuilder"/> API.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configure">
    /// A delegate that configures NitroCache using the fluent builder. Example:
    /// <code>
    /// services.AddNitroCache(options =>
    ///     options.WithRedis("localhost:6379")
    ///            .WithDefaultExpiration(TimeSpan.FromMinutes(10))
    ///            .WithLocalCache(512));
    /// </code>
    /// </param>
    /// <returns>The service collection.</returns>
    public static IServiceCollection AddNitroCache(
        this IServiceCollection services,
        Action<NitroCacheBuilder> configure)
    {
        var builder = new NitroCacheBuilder();
        configure(builder);
        return services.AddNitroCacheCore(builder.Options);
    }

    /// <summary>
    /// Adds NitroCache services to the service collection.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configure">Optional configuration action for <see cref="NitroCacheOptions"/>.</param>
    /// <returns>The service collection.</returns>
    public static IServiceCollection AddNitroCache(
        this IServiceCollection services,
        Action<NitroCacheOptions>? configure = null)
    {
        var options = new NitroCacheOptions();
        configure?.Invoke(options);
        return services.AddNitroCacheCore(options);
    }

    private static IServiceCollection AddNitroCacheCore(
        this IServiceCollection services,
        NitroCacheOptions options)
    {
        options.Validate();
        services.AddSingleton(options);

        // With AbortOnConnectFail = false the application starts without Redis, and the client keeps trying to connect
        services.TryAddSingleton<IConnectionMultiplexer>(_ =>
        {
            var redis = ConfigurationOptions.Parse(options.RedisConnectionString);
            var timeout = (int)options.RedisTimeout.TotalMilliseconds;
            redis.AbortOnConnectFail = false;
            redis.ConnectRetry = 1;
            redis.AsyncTimeout = timeout;
            redis.SyncTimeout = timeout;
            redis.BacklogPolicy = BacklogPolicy.FailFast;
            return ConnectionMultiplexer.Connect(redis);
        });

        services.AddSingleton<RedisGate>();
        services.AddSingleton(provider => new RedisCache(Options.Create(new RedisCacheOptions
        {
            ConnectionMultiplexerFactory = () => Task.FromResult(provider.GetRequiredService<IConnectionMultiplexer>()),
            InstanceName = options.KeyPrefix
        })));
        services.AddSingleton<IDistributedCache, ResilientDistributedCache>();

        if (options.MaximumLocalCacheSizeMB is { } megabytes)
        {
            services.Configure<MemoryCacheOptions>(memory => memory.SizeLimit = megabytes * 1024L * 1024L);
        }

        services.AddHybridCache();
        services.AddSingleton<CacheInvalidator>();
        services.AddSingleton<ICacheService, HybridCacheService>();
        services.AddSingleton<IDistributedLock, RedisDistributedLock>();

        return services;
    }
}
