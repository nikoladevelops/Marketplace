using Microsoft.Extensions.Caching.Memory;

namespace Marketplace.Api.Features.Auth;

// Wrong-password counts, per login exactly as typed (case ignored), whether an account has that login
// or not. Treating every login the same is what keeps the count from revealing anything:
//   - an unknown email asks for the security check after the same number of failures as a real one,
//     and forgets them after the same hour (when real accounts counted in the database for ever,
//     "still asks after an hour" meant "registered");
//   - "anna" and "anna@example.com" count separately, so failures on a user name do not reveal
//     which email belongs to it.
// Kept in a cache of its own with a size limit: random logins sent from many addresses must not grow
// the server's memory without end. When it is full, the oldest counts are dropped first.
public sealed class LoginFailures(int maxLogins = 100_000) : IDisposable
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

    // After a successful sign-in.
    public void Reset(string login) => _counts.Remove(Key(login));

    private static string Key(string login) => login.ToUpperInvariant();

    public void Dispose() => _counts.Dispose();
}
