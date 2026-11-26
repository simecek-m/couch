using Couch.Core.Pairing;
using Couch.Core.Settings;
using Microsoft.Extensions.Time.Testing;

namespace Couch.Core.Tests;

public class PairingTests
{
    private readonly FakeTimeProvider _time = new(DateTimeOffset.Parse("2026-11-26T12:00:00Z"));
    private readonly InMemorySettingsStore _settings = new();
    private readonly PairingService _pairing;

    public PairingTests() => _pairing = new PairingService(_settings, _time);

    private (string Token, string DeviceId) PairPhone(string name = "iPhone")
    {
        var start = _pairing.Start();
        var claim = _pairing.Claim(start.Key, name, "192.168.0.10");
        Assert.Equal(ClaimError.None, claim.Error);
        Assert.True(_pairing.Approve(claim.ClaimId!));
        var poll = _pairing.Poll(claim.ClaimId!, claim.Secret!);
        Assert.Equal(PollStatus.Approved, poll.Status);
        return (poll.Token!, poll.DeviceId!);
    }

    [Fact]
    public void Full_flow_gives_a_token_that_authenticates()
    {
        var (token, id) = PairPhone();

        var phone = _pairing.Authenticate(token);
        Assert.NotNull(phone);
        Assert.Equal(id, phone.Id);
        Assert.Equal("iPhone", phone.Name);
    }

    [Fact]
    public void Only_token_hash_is_stored()
    {
        var (token, _) = PairPhone();

        var stored = Assert.Single(_settings.Current.Phones);
        Assert.NotEqual(token, stored.TokenHash);
        Assert.Equal(64, stored.TokenHash.Length);
        Assert.DoesNotContain(token, System.Text.Json.JsonSerializer.Serialize(_settings.Current, CouchJson.Options));
    }

    [Fact]
    public void Code_is_four_digits_and_shown_on_both_sides()
    {
        var start = _pairing.Start();
        var claim = _pairing.Claim(start.Key, "iPhone", "c");

        Assert.Matches("^[0-9]{4}$", claim.Code!);
        Assert.Equal(claim.Code, _pairing.Snapshot().Claim!.Code);
        Assert.Equal(claim.Code, _pairing.Poll(claim.ClaimId!, claim.Secret!).Code);
    }

    [Fact]
    public void Key_expires_after_two_minutes()
    {
        var start = _pairing.Start();
        _time.Advance(TimeSpan.FromMinutes(2));

        Assert.Equal(ClaimError.InvalidKey, _pairing.Claim(start.Key, "iPhone", "c").Error);
    }

    [Fact]
    public void Key_can_be_used_only_once()
    {
        var start = _pairing.Start();
        var first = _pairing.Claim(start.Key, "iPhone", "a");
        _pairing.Reject(first.ClaimId!);

        Assert.Equal(ClaimError.InvalidKey, _pairing.Claim(start.Key, "Android", "b").Error);
    }

    [Fact]
    public void New_start_invalidates_previous_key()
    {
        var old = _pairing.Start();
        _pairing.Start();

        Assert.Equal(ClaimError.InvalidKey, _pairing.Claim(old.Key, "iPhone", "c").Error);
    }

    [Fact]
    public void Rejected_claim_gets_no_token()
    {
        var start = _pairing.Start();
        var claim = _pairing.Claim(start.Key, "iPhone", "c");
        Assert.True(_pairing.Reject(claim.ClaimId!));

        Assert.False(_pairing.Approve(claim.ClaimId!));
        Assert.Equal(PollStatus.Rejected, _pairing.Poll(claim.ClaimId!, claim.Secret!).Status);
        Assert.Empty(_settings.Current.Phones);
    }

    [Fact]
    public void Unconfirmed_claim_expires()
    {
        var start = _pairing.Start();
        var claim = _pairing.Claim(start.Key, "iPhone", "c");
        _time.Advance(TimeSpan.FromMinutes(3));

        Assert.False(_pairing.Approve(claim.ClaimId!));
        Assert.Equal(PollStatus.Expired, _pairing.Poll(claim.ClaimId!, claim.Secret!).Status);
    }

    [Fact]
    public void Poll_requires_the_claim_secret_and_delivers_token_once()
    {
        var start = _pairing.Start();
        var claim = _pairing.Claim(start.Key, "iPhone", "c");
        _pairing.Approve(claim.ClaimId!);

        Assert.Equal(PollStatus.Unknown, _pairing.Poll(claim.ClaimId!, "wrong").Status);
        Assert.Equal(PollStatus.Approved, _pairing.Poll(claim.ClaimId!, claim.Secret!).Status);
        Assert.Equal(PollStatus.Unknown, _pairing.Poll(claim.ClaimId!, claim.Secret!).Status);
    }

    [Fact]
    public void Claims_are_rate_limited_per_client()
    {
        _pairing.Start();
        for (var i = 0; i < PairingService.ClaimsPerMinutePerClient; i++)
            Assert.Equal(ClaimError.InvalidKey, _pairing.Claim("guess" + i, "x", "attacker").Error);

        Assert.Equal(ClaimError.RateLimited, _pairing.Claim("guess", "x", "attacker").Error);

        _time.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal(ClaimError.InvalidKey, _pairing.Claim("guess", "x", "attacker").Error);
    }

    [Fact]
    public void Removed_device_is_rejected_and_reported()
    {
        var (token, id) = PairPhone();
        string? removed = null;
        _pairing.DeviceRemoved += d => removed = d;

        Assert.True(_pairing.RemoveDevice(id));

        Assert.Equal(id, removed);
        Assert.Null(_pairing.Authenticate(token));
        Assert.Empty(_settings.Current.Phones);
    }

    [Fact]
    public void Wrong_or_empty_token_is_rejected()
    {
        PairPhone();

        Assert.Null(_pairing.Authenticate(null));
        Assert.Null(_pairing.Authenticate(""));
        Assert.Null(_pairing.Authenticate("nope"));
    }

    [Fact]
    public void Phone_name_is_cleaned()
    {
        var start = _pairing.Start();
        var claim = _pairing.Claim(start.Key, "  \u0007" + new string('a', 60) + "  ", "c");

        Assert.Equal(40, _pairing.Snapshot().Claim!.Name.Length);
        Assert.NotNull(claim.ClaimId);
    }

    [Fact]
    public void Short_code_uses_only_unambiguous_characters()
    {
        for (var i = 0; i < 50; i++)
        {
            var code = _pairing.Start().ShortCode;
            Assert.Equal(PairingService.ShortCodeLength, code.Length);
            Assert.All(code, ch => Assert.Contains(ch, PairingService.ShortCodeAlphabet));
            Assert.DoesNotContain(code, ch => "01OIL".Contains(ch));
        }
    }

    [Theory]
    [InlineData("{0}")]
    [InlineData("{1}")]
    [InlineData(" {2} ")]
    public void Short_code_pairs_and_tolerates_case_and_separators(string pattern)
    {
        var start = _pairing.Start();
        var c = start.ShortCode;
        var typed = string.Format(pattern, c, $"{c[..3]}-{c[3..]}".ToLowerInvariant(), $"{c[..3]} {c[3..]}");

        var claim = _pairing.Claim(typed, "iPhone", "c");
        Assert.Equal(ClaimError.None, claim.Error);
        Assert.True(_pairing.Approve(claim.ClaimId!));
        var poll = _pairing.Poll(claim.ClaimId!, claim.Secret!);
        Assert.NotNull(_pairing.Authenticate(poll.Token));
    }

    [Fact]
    public void Wrong_short_code_is_rejected()
    {
        var start = _pairing.Start();
        var wrong = start.ShortCode[0] == '2' ? "3" + start.ShortCode[1..] : "2" + start.ShortCode[1..];

        Assert.Equal(ClaimError.InvalidKey, _pairing.Claim(wrong, "iPhone", "c").Error);
        Assert.Equal(ClaimError.InvalidKey, _pairing.Claim("", "iPhone", "c").Error);
    }

    [Fact]
    public void Using_short_code_consumes_qr_key_and_vice_versa()
    {
        var a = _pairing.Start();
        var first = _pairing.Claim(a.ShortCode, "iPhone", "a");
        _pairing.Reject(first.ClaimId!);
        Assert.Equal(ClaimError.InvalidKey, _pairing.Claim(a.Key, "Android", "b").Error);

        var b = _pairing.Start();
        var second = _pairing.Claim(b.Key, "iPhone", "a");
        _pairing.Reject(second.ClaimId!);
        Assert.Equal(ClaimError.InvalidKey, _pairing.Claim(b.ShortCode, "Android", "b").Error);
    }

    [Fact]
    public void Short_code_expires_and_is_invalidated_by_cancel_and_restart()
    {
        var a = _pairing.Start();
        _time.Advance(TimeSpan.FromMinutes(2));
        Assert.Equal(ClaimError.InvalidKey, _pairing.Claim(a.ShortCode, "iPhone", "c").Error);

        var b = _pairing.Start();
        _pairing.Cancel();
        Assert.Equal(ClaimError.InvalidKey, _pairing.Claim(b.ShortCode, "iPhone", "c").Error);

        var c = _pairing.Start();
        _pairing.Start();
        Assert.Equal(ClaimError.InvalidKey, _pairing.Claim(c.ShortCode, "iPhone", "d").Error);
    }

    [Fact]
    public void Short_code_guesses_are_rate_limited()
    {
        _pairing.Start();
        for (var i = 0; i < PairingService.ClaimsPerMinutePerClient; i++)
            _pairing.Claim("ZZZZZ" + i, "x", "attacker");

        Assert.Equal(ClaimError.RateLimited, _pairing.Claim("ZZZZZZ", "x", "attacker").Error);
    }
}
