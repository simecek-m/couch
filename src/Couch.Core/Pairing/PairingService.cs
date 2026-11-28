using System.Security.Cryptography;
using System.Text;
using Couch.Core.Settings;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Couch.Core.Pairing;

public enum ClaimError { None, InvalidKey, RateLimited, Busy }

/// <param name="Key">Long key for the QR code.</param>
/// <param name="ShortCode">Short code to type in by hand. An iPhone home-screen app has its own storage and can't scan the QR.</param>
public sealed record PairingStart(string Key, string ShortCode, DateTimeOffset ExpiresAt);

public sealed record ClaimResult(ClaimError Error, string? ClaimId = null, string? Secret = null, string? Code = null);

public enum PollStatus { Pending, Approved, Rejected, Expired, Unknown }

public sealed record PollResult(PollStatus Status, string? Code = null, string? Token = null, string? DeviceId = null);

/// <summary>A phone waiting for confirmation on the PC.</summary>
public sealed record PendingClaim(string Id, string Name, string Code, DateTimeOffset ExpiresAt);

public sealed record PairingSnapshot(bool Active, DateTimeOffset? ExpiresAt, PendingClaim? Claim, string? CompletedName);

/// <summary>
/// Phone pairing: a one-time key from the QR or a short code to type in (2 minutes, single use) → the phone signs in with a name →
/// the PC and the phone show a four-digit code → after Allow the phone gets a permanent token. The PC stores only its hash.
/// </summary>
public sealed class PairingService
{
    public static readonly TimeSpan KeyLifetime = TimeSpan.FromMinutes(2);
    public static readonly TimeSpan ClaimLifetime = TimeSpan.FromMinutes(2);
    public const int ClaimsPerMinutePerClient = 5;
    public const int ClaimsPerMinuteTotal = 20;

    /// <summary>Short code characters: no 0/O and 1/I/L, so it can be typed reliably. 31⁶ ≈ 9·10⁸ combinations at 20 attempts a minute.</summary>
    public const string ShortCodeAlphabet = "23456789ABCDEFGHJKMNPQRSTUVWXYZ";
    public const int ShortCodeLength = 6;

    private readonly ISettingsStore _settings;
    private readonly TimeProvider _time;
    private readonly ILogger _log;
    private readonly object _gate = new();
    private readonly Dictionary<string, List<DateTimeOffset>> _attempts = new();
    private readonly List<DateTimeOffset> _allAttempts = [];
    private readonly Dictionary<string, DateTimeOffset> _lastSeenWritten = new();

    private string? _key;
    private string? _shortCode;
    private DateTimeOffset _keyExpires;
    private ClaimEntry? _claim;
    private string? _completedName;

    private sealed class ClaimEntry
    {
        public required string Id;
        public required string SecretHash;
        public required string Name;
        public required string Code;
        public required DateTimeOffset ExpiresAt;
        public PollStatus Status = PollStatus.Pending;
        public string? Token;
        public string? DeviceId;
    }

    public PairingService(ISettingsStore settings, TimeProvider? time = null, ILogger<PairingService>? log = null)
    {
        _settings = settings;
        _time = time ?? TimeProvider.System;
        _log = (ILogger?)log ?? NullLogger.Instance;
    }

    /// <summary>Pairing state changed (for the PC UI).</summary>
    public event Action? Changed;

    /// <summary>A paired phone was removed: close its connection.</summary>
    public event Action<string>? DeviceRemoved;

    /// <summary>The list of phones changed.</summary>
    public event Action? DevicesChanged;

    public PairingStart Start()
    {
        PairingStart result;
        lock (_gate)
        {
            // Only one pairing runs at a time: a new start cancels the previous one.
            _key = RandomToken();
            _shortCode = RandomShortCode();
            _keyExpires = _time.GetUtcNow() + KeyLifetime;
            _claim = null;
            _completedName = null;
            result = new PairingStart(_key, _shortCode, _keyExpires);
        }
        _log.LogInformation("Pairing started, valid until {Expires}", result.ExpiresAt);
        Changed?.Invoke();
        return result;
    }

    public void Cancel()
    {
        lock (_gate)
        {
            _key = null;
            _shortCode = null;
            _claim = null;
            _completedName = null;
        }
        Changed?.Invoke();
    }

    public PairingSnapshot Snapshot()
    {
        lock (_gate)
        {
            var now = _time.GetUtcNow();
            var keyActive = _key is not null && now < _keyExpires;
            var claim = _claim is { Status: PollStatus.Pending } c && now < c.ExpiresAt
                ? new PendingClaim(c.Id, c.Name, c.Code, c.ExpiresAt)
                : null;
            return new PairingSnapshot(keyActive || claim is not null, keyActive ? _keyExpires : null, claim, _completedName);
        }
    }

    /// <param name="key">The key from the QR, or the short code typed in from the PC (case, spaces and dashes don't matter).</param>
    public ClaimResult Claim(string key, string name, string client)
    {
        ClaimResult result;
        lock (_gate)
        {
            var now = _time.GetUtcNow();
            if (!AllowAttempt(client, now))
                return new ClaimResult(ClaimError.RateLimited);

            if (_key is null || _shortCode is null || now >= _keyExpires)
                return new ClaimResult(ClaimError.InvalidKey);
            // Always do both comparisons, so the response time doesn't reveal which form matched.
            var keyOk = FixedEquals(key, _key);
            var codeOk = FixedEquals(NormalizeShortCode(key), _shortCode);
            if (!keyOk && !codeOk)
                return new ClaimResult(ClaimError.InvalidKey);

            if (_claim is { Status: PollStatus.Pending } && now < _claim.ExpiresAt)
                return new ClaimResult(ClaimError.Busy);

            // Both the key and the code are single use.
            _key = null;
            _shortCode = null;

            name = CleanName(name);
            var secret = RandomToken();
            _claim = new ClaimEntry
            {
                Id = Guid.NewGuid().ToString("N"),
                SecretHash = Hash(secret),
                Name = name,
                Code = RandomNumberGenerator.GetInt32(0, 10000).ToString("D4"),
                ExpiresAt = now + ClaimLifetime,
            };
            result = new ClaimResult(ClaimError.None, _claim.Id, secret, _claim.Code);
        }
        _log.LogInformation("Phone {Name} requests pairing", name);
        Changed?.Invoke();
        return result;
    }

    public bool Approve(string claimId)
    {
        string name;
        lock (_gate)
        {
            var c = _claim;
            if (c is null || c.Id != claimId || c.Status != PollStatus.Pending || _time.GetUtcNow() >= c.ExpiresAt)
                return false;

            var token = RandomToken();
            var phone = new PairedPhone
            {
                Id = Guid.NewGuid().ToString("N")[..12],
                Name = c.Name,
                TokenHash = Hash(token),
                PairedAt = _time.GetUtcNow(),
            };
            _settings.Update(s => s.Phones.Add(phone));
            c.Status = PollStatus.Approved;
            c.Token = token;
            c.DeviceId = phone.Id;
            _completedName = c.Name;
            name = c.Name;
        }
        _log.LogInformation("Phone {Name} paired", name);
        Changed?.Invoke();
        DevicesChanged?.Invoke();
        return true;
    }

    public bool Reject(string claimId)
    {
        lock (_gate)
        {
            var c = _claim;
            if (c is null || c.Id != claimId || c.Status != PollStatus.Pending) return false;
            c.Status = PollStatus.Rejected;
        }
        _log.LogInformation("Pairing rejected");
        Changed?.Invoke();
        return true;
    }

    /// <summary>The phone asks for the result. Returns the token only once.</summary>
    public PollResult Poll(string claimId, string secret)
    {
        lock (_gate)
        {
            var c = _claim;
            if (c is null || c.Id != claimId || !FixedEquals(Hash(secret), c.SecretHash))
                return new PollResult(PollStatus.Unknown);

            switch (c.Status)
            {
                case PollStatus.Approved:
                    var r = new PollResult(PollStatus.Approved, c.Code, c.Token, c.DeviceId);
                    _claim = null;
                    return r;
                case PollStatus.Rejected:
                    _claim = null;
                    return new PollResult(PollStatus.Rejected);
                default:
                    if (_time.GetUtcNow() >= c.ExpiresAt)
                    {
                        _claim = null;
                        return new PollResult(PollStatus.Expired);
                    }
                    return new PollResult(PollStatus.Pending, c.Code);
            }
        }
    }

    /// <summary>Verifies a device token. Hashes are compared in constant time.</summary>
    public PairedPhone? Authenticate(string? token)
    {
        if (string.IsNullOrEmpty(token) || token.Length > 200) return null;
        var hash = Encoding.ASCII.GetBytes(Hash(token));
        PairedPhone? match = null;
        foreach (var p in _settings.Current.Phones)
        {
            if (CryptographicOperations.FixedTimeEquals(hash, Encoding.ASCII.GetBytes(p.TokenHash)))
                match = p;
        }
        if (match is not null) TouchLastSeen(match.Id);
        return match;
    }

    public IReadOnlyList<PairedPhone> Devices => _settings.Current.Phones;

    public bool RemoveDevice(string id)
    {
        bool removed = false;
        _settings.Update(s => removed = s.Phones.RemoveAll(p => p.Id == id) > 0);
        if (!removed) return false;
        _log.LogInformation("Phone {Id} removed", id);
        DeviceRemoved?.Invoke(id);
        DevicesChanged?.Invoke();
        return true;
    }

    private void TouchLastSeen(string id)
    {
        var now = _time.GetUtcNow();
        lock (_gate)
        {
            // Write to disk at most once a minute.
            if (_lastSeenWritten.TryGetValue(id, out var last) && now - last < TimeSpan.FromMinutes(1)) return;
            _lastSeenWritten[id] = now;
        }
        _settings.Update(s =>
        {
            var p = s.Phones.FirstOrDefault(x => x.Id == id);
            if (p is not null) p.LastSeen = now;
        });
    }

    private bool AllowAttempt(string client, DateTimeOffset now)
    {
        var window = now - TimeSpan.FromMinutes(1);
        _allAttempts.RemoveAll(t => t <= window);
        if (!_attempts.TryGetValue(client, out var list)) _attempts[client] = list = [];
        list.RemoveAll(t => t <= window);
        if (list.Count >= ClaimsPerMinutePerClient || _allAttempts.Count >= ClaimsPerMinuteTotal) return false;
        list.Add(now);
        _allAttempts.Add(now);
        return true;
    }

    private static string CleanName(string? name)
    {
        var n = new string((name ?? "").Where(ch => !char.IsControl(ch)).ToArray()).Trim();
        if (n.Length == 0) n = "Phone";
        return n.Length > 40 ? n[..40] : n;
    }

    /// <summary>Uppercase, without spaces and dashes: "k7m-4qx" → "K7M4QX".</summary>
    public static string NormalizeShortCode(string? input) =>
        new string((input ?? "").Where(char.IsAsciiLetterOrDigit).Select(char.ToUpperInvariant).Take(64).ToArray());

    private static string RandomShortCode() =>
        new string(Enumerable.Range(0, ShortCodeLength).Select(_ => ShortCodeAlphabet[RandomNumberGenerator.GetInt32(ShortCodeAlphabet.Length)]).ToArray());

    internal static string RandomToken() => Base64Url(RandomNumberGenerator.GetBytes(32));

    internal static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    private static bool FixedEquals(string a, string b) =>
        CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(a), Encoding.UTF8.GetBytes(b));

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
