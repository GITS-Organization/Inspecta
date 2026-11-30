using System.Collections.Concurrent;

namespace Inspecta.Application.Services;

/// <summary>Counts failed sign-ins so that guessing a password is slow, without letting a stranger lock someone else out.</summary>
public interface ILoginAttemptTracker
{
    /// <summary>How long this email from this address is still locked, or null when it may try.</summary>
    TimeSpan? LockedFor(string email, string? source = null);

    void RecordFailure(string email, string? source = null);

    void RecordSuccess(string email, string? source = null);

    /// <summary>Lifts every lock of this email, from every address (a new password set by a manager or admin).</summary>
    void ClearAll(string email);
}

/// <summary>
/// Five failed sign-ins of one email from one address within fifteen minutes lock that email for that address for fifteen minutes, so a
/// stranger who only knows a coordinator's email (it is printed on every quotation) cannot lock the real person out from their own address.
/// A wider cap of thirty failures for the email from all addresses together still stops a guesser who changes address. Both locks count
/// unknown emails too, so they reveal nothing about who has an account. The counters live in memory: the service runs as one instance, and a
/// restart only forgets them.
/// </summary>
public sealed class LoginAttemptTracker(TimeProvider? clock = null) : ILoginAttemptTracker
{
    public const int MaxFailures = 5;
    public const int MaxFailuresAllAddresses = 30;
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(15);
    public static readonly TimeSpan Lockout = TimeSpan.FromMinutes(15);
    private const int MaxTrackedKeys = 100_000;

    private readonly TimeProvider clock = clock ?? TimeProvider.System;
    private readonly ConcurrentDictionary<string, State> states = new();

    public TimeSpan? LockedFor(string email, string? source = null)
    {
        var now = clock.GetUtcNow();
        var pair = Remaining(PairKey(email, source), now);
        var all = Remaining(EmailKey(email), now);
        return pair is null ? all : all is null ? pair : pair > all ? pair : all;
    }

    public void RecordFailure(string email, string? source = null)
    {
        var now = clock.GetUtcNow();
        if (states.Count >= MaxTrackedKeys) Purge(now);
        Count(PairKey(email, source), MaxFailures, now);
        Count(EmailKey(email), MaxFailuresAllAddresses, now);
    }

    public void RecordSuccess(string email, string? source = null)
    {
        states.TryRemove(PairKey(email, source), out _);
        states.TryRemove(EmailKey(email), out _);
    }

    public void ClearAll(string email)
    {
        var key = EmailKey(email);
        foreach (var existing in states.Keys)
            if (existing == key || existing.StartsWith(key + "|", StringComparison.Ordinal)) states.TryRemove(existing, out _);
    }

    private TimeSpan? Remaining(string key, DateTimeOffset now)
    {
        if (!states.TryGetValue(key, out var state)) return null;
        lock (state)
        {
            var remaining = state.LockedUntil - now;
            return remaining > TimeSpan.Zero ? remaining : null;
        }
    }

    private void Count(string key, int max, DateTimeOffset now)
    {
        var state = states.GetOrAdd(key, _ => new State());
        lock (state)
        {
            if (now - state.WindowStart > Window)
            {
                state.WindowStart = now;
                state.Failures = 0;
            }

            state.Failures++;
            if (state.Failures >= max)
            {
                state.LockedUntil = now + Lockout;
                state.Failures = 0;
                state.WindowStart = now;
            }
        }
    }

    private static string EmailKey(string email) => (email ?? string.Empty).Trim().ToLowerInvariant();

    private static string PairKey(string email, string? source) => EmailKey(email) + "|" + (source ?? string.Empty).Trim();

    // Keeps memory bounded when somebody tries many different emails or addresses: old, unlocked entries go first.
    private void Purge(DateTimeOffset now)
    {
        foreach (var (key, state) in states)
        {
            lock (state)
            {
                if (state.LockedUntil <= now && now - state.WindowStart > Window) states.TryRemove(key, out _);
            }
        }
    }

    private sealed class State
    {
        public int Failures;
        public DateTimeOffset WindowStart = DateTimeOffset.MinValue;
        public DateTimeOffset LockedUntil = DateTimeOffset.MinValue;
    }
}
