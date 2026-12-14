using Microsoft.Extensions.Caching.Memory;

namespace Marketplace.Api.Features.Auth;

// Wrong-password counts for logins that match no account (see AuthEndpoints.LoginAsync); real
// accounts count in the database instead. Kept for an hour, in a cache of its own with a size limit:
// random logins sent from many addresses must not grow the server's memory without end. When it is
// full, the oldest counts are dropped first.
public sealed class UnknownLoginFailures(int maxLogins = 100_000) : IDisposable
{
    private static readonly TimeSpan KeepFor = TimeSpan.FromHours(1);
    private readonly MemoryCache _counts = new(new MemoryCacheOptions { SizeLimit = maxLogins, CompactionPercentage = 0.25 });
    private readonly Lock _lock = new();

    public int TrackedLogins => _counts.Count;

    public int Count(string login) => _counts.Get<int>(Key(login));

    public void Add(string login)
    {
        string key = Key(login);

        lock (_lock)
        {
            _counts.Set(key, _counts.Get<int>(key) + 1, new MemoryCacheEntryOptions { Size = 1, AbsoluteExpirationRelativeToNow = KeepFor });
        }
    }

    private static string Key(string login) => login.ToUpperInvariant();

    public void Dispose() => _counts.Dispose();
}
