using System.Diagnostics;
using NitroCache.Library;
using StackExchange.Redis;
using Testcontainers.Redis;

namespace NitroCache.Tests;

/// <summary>A real Redis in Docker, shared by the tests below.</summary>
public sealed class RedisFixture : IAsyncLifetime
{
    public RedisContainer Container { get; } = new RedisBuilder("redis:8-alpine").Build();

    public Task InitializeAsync() => Container.StartAsync();

    public Task DisposeAsync() => Container.DisposeAsync().AsTask();
}

[Trait("Category", "Docker")]
public sealed class RedisTests(RedisFixture fixture) : IClassFixture<RedisFixture>
{
    private readonly RedisContainer _redis = fixture.Container;

    // Keeps the tests apart, because they share one Redis
    private readonly string _prefix = $"{Guid.NewGuid():N}:";

    [Fact]
    public async Task Expirations_are_applied_to_redis_and_to_memory()
    {
        await using var server = StartServer(options =>
        {
            options.DefaultExpiration = TimeSpan.FromSeconds(90);
            options.LocalCacheExpiration = TimeSpan.FromMilliseconds(300);
        });
        var redis = server.Get<IConnectionMultiplexer>().GetDatabase();

        await server.ReadAsync("key", "old");
        await EventuallyAsync(async () => await redis.KeyExistsAsync(_prefix + "key"));
        Assert.InRange((await redis.KeyTimeToLiveAsync(_prefix + "key"))!.Value.TotalSeconds, 60, 90);

        // Without the entry in Redis, only the memory can still have it
        await redis.KeyDeleteAsync(_prefix + "key");
        Assert.Equal("old", await server.ReadAsync("key", "new"));
        await Task.Delay(500);
        Assert.Equal("new", await server.ReadAsync("key", "new"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task An_invalidation_reaches_the_memory_of_other_servers(bool byTag)
    {
        await using var first = StartServer();
        await using var second = StartServer();
        await ShareAsync(first, second);

        // The second server never created the entry itself
        await (byTag ? second.Cache.RemoveByTagAsync("tag") : second.Cache.RemoveAsync("key"));

        await EventuallyAsync(async () => await first.ReadAsync("key", "new", "tag") == "new");
        Assert.NotEqual("old", await second.ReadAsync("key", "newer", "tag"));
    }

    [Fact]
    public async Task Applications_with_different_prefixes_do_not_touch_each_other()
    {
        await using var shop = StartServer(options => options.KeyPrefix = "shop:");
        await using var blog = StartServer(options => options.KeyPrefix = "blog:");
        Assert.Equal("shop", await shop.ReadAsync("key", "shop", "tag"));
        Assert.Equal("blog", await blog.ReadAsync("key", "blog", "tag"));

        await shop.Cache.RemoveByTagAsync("tag");
        await Task.Delay(300);

        Assert.Equal("blog", await blog.ReadAsync("key", "new", "tag"));
    }

    [Fact]
    public async Task An_invalidation_during_an_outage_reaches_other_servers_afterwards()
    {
        await using var first = StartServer();
        await using var second = StartServer();
        await ShareAsync(first, second);

        await _redis.PauseAsync();
        try
        {
            // Redis hangs now, which is worse than a refused connection: every call runs into its timeout
            await second.Cache.RemoveByTagAsync("tag");
            for (var i = 0; i < 3; i++)
            {
                await second.ReadAsync($"during outage {i}", "value");
            }

            var watch = Stopwatch.StartNew();
            Assert.Equal("value", await second.ReadAsync("after the breaker opened", "value"));
            Assert.InRange(watch.Elapsed, TimeSpan.Zero, TimeSpan.FromMilliseconds(500));
            Assert.Equal("old", await first.ReadAsync("key", "new", "tag"));
        }
        finally
        {
            await _redis.UnpauseAsync();
        }

        await EventuallyAsync(async () =>
        {
            // Any use of the cache after the outage is enough to send what was missed
            await second.ReadAsync(Guid.NewGuid().ToString(), "value");
            return await first.ReadAsync("key", "new", "tag") == "new";
        });
    }

    [Fact]
    public async Task Only_one_server_at_a_time_gets_the_lock()
    {
        await using var first = StartServer();
        await using var second = StartServer();
        var inside = 0;
        var overlapped = false;

        async Task<bool> WorkAsync(Server server) => await server.Get<IDistributedLock>().ExecuteWithLockAsync(
            "job", TimeSpan.FromSeconds(10), async () =>
            {
                overlapped |= Interlocked.Increment(ref inside) > 1;
                await Task.Delay(300);
                Interlocked.Decrement(ref inside);
            });

        Assert.All(await Task.WhenAll(WorkAsync(first), WorkAsync(second)), Assert.True);
        Assert.False(overlapped);
    }

    private Server StartServer(Action<NitroCacheOptions>? configure = null) =>
        new(_redis.GetConnectionString(), options =>
        {
            options.KeyPrefix = _prefix;
            configure?.Invoke(options);
        });

    /// <summary>Creates an entry on the first server and lets the second one read it from Redis into its memory.</summary>
    private async Task ShareAsync(Server first, Server second)
    {
        Assert.Equal("old", await first.ReadAsync("key", "old", "tag"));
        await EventuallyAsync(async () => await first.Get<IConnectionMultiplexer>().GetDatabase().KeyExistsAsync(_prefix + "key"));
        Assert.Equal("old", await second.ReadAsync("key", "not read from Redis", "tag"));
    }

    private static async Task EventuallyAsync(Func<Task<bool>> condition)
    {
        var watch = Stopwatch.StartNew();
        while (!await condition())
        {
            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(20), "The condition was not met in time.");
            await Task.Delay(100);
        }
    }
}
