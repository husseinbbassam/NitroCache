using System.Collections.Concurrent;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.Logging;
using StackExchange.Redis;

namespace NitroCache.Library;

/// <summary>
/// Removes entries here, in Redis and in the memory of every other process that uses the same Redis and key prefix.
/// HybridCache does the first two. The third needs a message, sent with Redis pub/sub.
/// </summary>
internal sealed class CacheInvalidator : IDisposable
{
    private const char Tag = 'T';
    private const char Key = 'K';

    private readonly HybridCache _cache;
    private readonly RedisGate _gate;
    private readonly ILogger<CacheInvalidator> _logger;
    private readonly RedisChannel _channel;
    private readonly string _sender = Guid.NewGuid().ToString("N");

    // Invalidations that Redis has not seen, repeated as soon as it answers again
    private readonly ConcurrentDictionary<(char Kind, string Name), byte> _pending = new();
    private int _replaying;

    public CacheInvalidator(HybridCache cache, RedisGate gate, NitroCacheOptions options, ILogger<CacheInvalidator> logger)
    {
        _cache = cache;
        _gate = gate;
        _logger = logger;
        _channel = RedisChannel.Literal(options.KeyPrefix + "invalidations");

        // Fire and forget: when Redis is down now, the client subscribes once it is connected
        gate.Connection.GetSubscriber().Subscribe(_channel, (channel, message) => _ = ReceiveAsync(message), CommandFlags.FireAndForget);
        gate.Connection.ConnectionRestored += OnConnectionRestored;
        gate.Succeeded += ReplayPending;
    }

    public Task RemoveTagAsync(string tag, CancellationToken cancellationToken) => RemoveAsync(Tag, tag, cancellationToken);

    public Task RemoveKeyAsync(string key, CancellationToken cancellationToken) => RemoveAsync(Key, key, cancellationToken);

    private async Task RemoveAsync(char kind, string name, CancellationToken cancellationToken)
    {
        bool redisFailed;
        using (var scope = new InvalidationScope(localOnly: false))
        {
            await RemoveFromCacheAsync(kind, name, cancellationToken);
            redisFailed = scope.RedisFailed;
        }

        // Redis is changed first, so that a process that gets the message does not read the old value from it again
        var published = !redisFailed && await _gate.TryAsync(
            _ => _gate.Connection.GetSubscriber().PublishAsync(_channel, $"{_sender}{kind}{name}"), cancellationToken);

        if (!published)
        {
            _pending[(kind, name)] = 0;
            _logger.LogWarning("Redis is not available. {Name} was invalidated in this process only, and will be sent later", name);
        }
    }

    private ValueTask RemoveFromCacheAsync(char kind, string name, CancellationToken cancellationToken) => kind == Tag
        ? _cache.RemoveByTagAsync(name, cancellationToken)
        : _cache.RemoveAsync(name, cancellationToken);

    private async Task ReceiveAsync(string? message)
    {
        if (message is null || message.Length <= _sender.Length + 1 || message.StartsWith(_sender, StringComparison.Ordinal))
        {
            return;
        }

        try
        {
            using var scope = new InvalidationScope(localOnly: true);
            await RemoveFromCacheAsync(message[_sender.Length], message[(_sender.Length + 1)..], CancellationToken.None);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "An invalidation from another process failed");
        }
    }

    private void OnConnectionRestored(object? sender, ConnectionFailedEventArgs args) => ReplayPending();

    private void ReplayPending()
    {
        if (_pending.IsEmpty || Interlocked.Exchange(ref _replaying, 1) == 1)
        {
            return;
        }

        _ = Task.Run(async () =>
        {
            try
            {
                foreach (var (kind, name) in _pending.Keys)
                {
                    // Goes back into the list if Redis fails again
                    _pending.TryRemove((kind, name), out _);
                    await RemoveAsync(kind, name, CancellationToken.None);
                }
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "Repeating the invalidations failed");
            }
            finally
            {
                Volatile.Write(ref _replaying, 0);
            }
        });
    }

    public void Dispose()
    {
        _gate.Succeeded -= ReplayPending;
        _gate.Connection.ConnectionRestored -= OnConnectionRestored;
    }
}
