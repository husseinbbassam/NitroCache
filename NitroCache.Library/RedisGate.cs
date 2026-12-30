using Microsoft.Extensions.Logging;
using Polly;
using Polly.CircuitBreaker;
using StackExchange.Redis;

namespace NitroCache.Library;

/// <summary>
/// Every Redis call goes through here. A failing call is logged and reported as failed, never thrown.
/// After repeated failures the calls stop for a few seconds, so that requests do not wait for a dead Redis.
/// </summary>
internal sealed class RedisGate
{
    private readonly ILogger<RedisGate> _logger;
    private readonly ResiliencePipeline _circuitBreaker;

    public RedisGate(IConnectionMultiplexer connection, ILogger<RedisGate> logger)
    {
        Connection = connection;
        _logger = logger;
        _circuitBreaker = new ResiliencePipelineBuilder()
            .AddCircuitBreaker(new CircuitBreakerStrategyOptions
            {
                FailureRatio = 0.5,
                MinimumThroughput = 3,
                SamplingDuration = TimeSpan.FromSeconds(30),
                BreakDuration = TimeSpan.FromSeconds(5),
                OnOpened = args =>
                {
                    _logger.LogWarning(args.Outcome.Exception,
                        "Redis is not available. Using only the memory of this process for {Seconds} seconds",
                        args.BreakDuration.TotalSeconds);
                    return default;
                },
                OnClosed = _ =>
                {
                    _logger.LogInformation("Redis is available again");
                    return default;
                }
            })
            .Build();
    }

    public IConnectionMultiplexer Connection { get; }

    /// <summary>Raised after a call to Redis has worked.</summary>
    public event Action? Succeeded;

    /// <returns>True when the call worked.</returns>
    public async ValueTask<bool> TryAsync(Func<CancellationToken, Task> call, CancellationToken cancellationToken = default)
    {
        try
        {
            await _circuitBreaker.ExecuteAsync(async token => await call(token), cancellationToken);
        }
        catch (BrokenCircuitException)
        {
            return false;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger.LogDebug(exception, "A Redis call failed");
            return false;
        }

        Succeeded?.Invoke();
        return true;
    }
}
