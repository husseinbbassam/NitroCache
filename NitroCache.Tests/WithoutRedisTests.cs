using System.Diagnostics;
using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using NitroCache.Api.Database;

namespace NitroCache.Tests;

public sealed class WithoutRedisTests
{
    [Fact]
    public async Task The_configured_default_expiration_is_used()
    {
        await using var server = new Server(Server.NoRedis, options =>
            options.DefaultExpiration = options.LocalCacheExpiration = TimeSpan.FromMilliseconds(300));

        Assert.Equal("old", await server.ReadAsync("key", "old"));
        Assert.Equal("old", await server.ReadAsync("key", "new"));
        await Task.Delay(500);
        Assert.Equal("new", await server.ReadAsync("key", "new"));
    }

    [Fact]
    public async Task The_configured_memory_limit_is_used()
    {
        await using var server = new Server(Server.NoRedis, options => options.MaximumLocalCacheSizeMB = 1);

        for (var i = 0; i < 40; i++)
        {
            await server.ReadAsync($"key{i}", new string('x', 100_000));
        }

        Assert.InRange(((MemoryCache)server.Get<IMemoryCache>()).Count, 1, 10);
    }

    [Fact]
    public async Task Parallel_reads_of_one_key_run_the_factory_once()
    {
        await using var server = new Server(Server.NoRedis);
        var calls = 0;

        await Task.WhenAll(Enumerable.Range(0, 50).Select(_ => server.Cache.GetOrSetAsync("key", async token =>
        {
            Interlocked.Increment(ref calls);
            await Task.Delay(200, token);
            return "value";
        })));

        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task Invalidation_works_in_this_process_and_does_not_throw()
    {
        await using var server = new Server(Server.NoRedis);
        await server.ReadAsync("tagged", "old", "tag");
        await server.ReadAsync("other", "old", "another tag");

        await server.Cache.RemoveByTagAsync("tag");

        Assert.Equal("new", await server.ReadAsync("tagged", "new", "tag"));
        Assert.Equal("old", await server.ReadAsync("other", "new", "another tag"));

        await server.Cache.RemoveAsync("other");
        Assert.Equal("new", await server.ReadAsync("other", "new", "another tag"));
    }

    [Fact]
    public async Task Refresh_replaces_the_value()
    {
        await using var server = new Server(Server.NoRedis);
        await server.ReadAsync("key", "old");

        Assert.Equal("new", await server.Cache.RefreshAsync("key", _ => Task.FromResult("new")));
        Assert.Equal("new", await server.ReadAsync("key", "newer"));
    }

    [Fact]
    public async Task The_api_answers_quickly_and_invalidates_a_category_in_any_letter_case()
    {
        await using var api = new WebApplicationFactory<MockDatabase>()
            .WithWebHostBuilder(builder => builder.UseSetting("Redis:ConnectionString", Server.NoRedis));
        var client = api.CreateClient();
        var database = api.Services.GetRequiredService<MockDatabase>();
        await client.GetAsync("/api/products/1");

        // The original waited more than 5 seconds for each new entry and answered a delete with 500
        var watch = Stopwatch.StartNew();
        await client.GetAsync("/api/products/category/Books");
        await client.GetAsync("/api/products/category/books");
        Assert.Equal(2, database.QueryCount);

        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync("/api/products/category/BOOKS/cache")).StatusCode);
        await client.GetAsync("/api/products/category/books");
        Assert.Equal(3, database.QueryCount);
        Assert.InRange(watch.Elapsed, TimeSpan.Zero, TimeSpan.FromSeconds(4));
    }
}
