using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NitroCache.Library;

namespace NitroCache.Tests;

/// <summary>One application instance: it has its own memory and may share a Redis with others.</summary>
public sealed class Server : IAsyncDisposable
{
    /// <summary>Nothing listens on this port.</summary>
    public const string NoRedis = "127.0.0.1:1";

    private readonly ServiceProvider _services;

    public Server(string redis, Action<NitroCacheOptions>? configure = null)
    {
        _services = new ServiceCollection()
            .AddLogging(logging => logging.SetMinimumLevel(LogLevel.Warning))
            .AddNitroCache((NitroCacheOptions options) =>
            {
                options.RedisConnectionString = redis;
                configure?.Invoke(options);
            })
            .BuildServiceProvider();
        Cache = Get<ICacheService>();
    }

    public ICacheService Cache { get; }

    public T Get<T>() where T : notnull => _services.GetRequiredService<T>();

    /// <summary>Returns the cached value, or stores and returns <paramref name="current"/>.</summary>
    public Task<string?> ReadAsync(string key, string current, params string[] tags) =>
        Cache.GetOrSetWithTagsAsync(key, _ => Task.FromResult(current), tags);

    public ValueTask DisposeAsync() => _services.DisposeAsync();
}
