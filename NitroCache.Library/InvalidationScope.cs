namespace NitroCache.Library;

/// <summary>
/// Tells <see cref="ResilientDistributedCache"/> that the current call is part of an invalidation, and remembers
/// whether Redis could be reached. HybridCache itself does not report this.
/// </summary>
internal sealed class InvalidationScope : IDisposable
{
    private static readonly AsyncLocal<InvalidationScope?> CurrentScope = new();

    /// <param name="localOnly">
    /// True for an invalidation that came from another process, which has already changed Redis.
    /// </param>
    public InvalidationScope(bool localOnly)
    {
        LocalOnly = localOnly;
        CurrentScope.Value = this;
    }

    public static InvalidationScope? Current => CurrentScope.Value;

    public bool LocalOnly { get; }

    public bool RedisFailed { get; set; }

    public void Dispose() => CurrentScope.Value = null;
}
