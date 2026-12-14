using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace Marketplace.Api.Features.Auth;

public sealed record ChallengeResponse(string Salt, string Hash, int MaxNumber, string Token);

// The solved challenge, sent with a registration or a login.
public sealed record ProofOfWork([property: Required, StringLength(1000)] string Token, int Number);

public sealed class ChallengeOptions
{
    // The browser tries on average MaxNumber / 2 hashes: about a second. Tests use a small number.
    public int MaxNumber { get; set; } = 100_000;
}

// Proof of work against bots, the idea behind ALTCHA, without a third-party service or tracking:
//   1. The server picks a secret number n and sends salt + SHA-256(salt + n).
//   2. The browser tries n = 0, 1, 2, ... until the hash matches (about a second of work).
//   3. The server checks the answer. For one person that second is nothing; for a bot that wants
//      thousands of accounts or millions of password guesses it adds up.
// The secret number travels inside the token, encrypted and signed with ASP.NET Data Protection,
// so the server stores nothing until a challenge is used. Each challenge works once and for 10 minutes.
public sealed class Challenges(IDataProtectionProvider protection, TimeProvider time, IOptions<ChallengeOptions> options, IMemoryCache cache)
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);

    private readonly IDataProtector _protector = protection.CreateProtector("Marketplace.Challenge");

    // Tokens already used are remembered until they expire anyway (in memory: right for one API instance).
    // The lock makes "is it used? then mark it" one step, so two parallel requests cannot both use a token.
    private readonly Lock _lock = new();

    public ChallengeResponse Create()
    {
        int maxNumber = options.Value.MaxNumber;
        string salt = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(12));
        int number = RandomNumberGenerator.GetInt32(0, maxNumber + 1);
        long expires = time.GetUtcNow().Add(Lifetime).ToUnixTimeSeconds();

        string token = _protector.Protect($"{number}:{expires}");

        return new ChallengeResponse(salt, Hash(salt, number), maxNumber, token);
    }

    // True when the proof answers a challenge this server issued, which has not expired and
    // was not used before. A used proof is remembered, so it cannot be replayed.
    public bool TryUse(ProofOfWork? proof)
    {
        if (proof is null || !TryRead(proof.Token, out int number, out DateTimeOffset expires))
        {
            return false;
        }

        DateTimeOffset now = time.GetUtcNow();

        if (number != proof.Number || now > expires)
        {
            return false;
        }

        string key = $"challenge-used:{proof.Token}";

        lock (_lock)
        {
            if (cache.TryGetValue(key, out _))
            {
                return false;
            }

            cache.Set(key, true, expires);
            return true;
        }
    }

    public static string Hash(string salt, int number) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(salt + number)));

    private bool TryRead(string token, out int number, out DateTimeOffset expires)
    {
        number = 0;
        expires = default;

        try
        {
            string[] parts = _protector.Unprotect(token).Split(':');
            number = int.Parse(parts[0]);
            expires = DateTimeOffset.FromUnixTimeSeconds(long.Parse(parts[1]));
            return true;
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException or IndexOutOfRangeException)
        {
            return false; // forged, damaged or from another server
        }
    }
}
