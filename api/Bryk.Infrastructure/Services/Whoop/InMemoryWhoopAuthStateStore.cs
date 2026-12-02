using System.Collections.Concurrent;
using System.Security.Cryptography;
using Bryk.Application.Connections.Whoop;

namespace Bryk.Infrastructure.Services.Whoop;

/// <summary>
/// In-memory OAuth state store (register as a singleton). WHOOP's docs require the state to be eight
/// characters, so it is exactly eight random alphanumerics, single-use and valid for
/// <see cref="Lifetime"/>. Pending states are lost on restart, which only means starting the connect again.
/// </summary>
public class InMemoryWhoopAuthStateStore(TimeProvider? clock = null) : IWhoopAuthStateStore
{
    public const int StateLength = 8;
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);

    private const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789";

    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private readonly ConcurrentDictionary<string, (Guid AthleteId, DateTimeOffset ExpiresAt)> _pending = new();

    public string Issue(Guid athleteId)
    {
        PurgeExpired();
        string state;
        do
        {
            state = RandomNumberGenerator.GetString(Alphabet, StateLength);
        }
        while (!_pending.TryAdd(state, (athleteId, _clock.GetUtcNow() + Lifetime)));
        return state;
    }

    public Guid? Consume(string state)
    {
        if (!_pending.TryRemove(state, out var entry))
        {
            return null;
        }
        return entry.ExpiresAt > _clock.GetUtcNow() ? entry.AthleteId : null;
    }

    private void PurgeExpired()
    {
        var now = _clock.GetUtcNow();
        foreach (var (key, value) in _pending)
        {
            if (value.ExpiresAt <= now)
            {
                _pending.TryRemove(key, out _);
            }
        }
    }
}
