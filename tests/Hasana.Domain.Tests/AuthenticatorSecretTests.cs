using Hasana.Domain.AuthenticatorCodes;

namespace Hasana.Domain.Tests;

public sealed class AuthenticatorSecretTests
{
    /// <summary>The ASCII bytes "12345678901234567890" in Base32, the secret RFC 6238 gives its test values for.</summary>
    private static readonly AuthenticatorSecret RFC_SECRET = new("GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ");

    private static readonly DateTimeOffset AT_59_SECONDS = DateTimeOffset.FromUnixTimeSeconds(59);

    [Theory]
    [InlineData(59, "287082")]
    [InlineData(1111111109, "081804")]
    [InlineData(1111111111, "050471")]
    [InlineData(1234567890, "005924")]
    [InlineData(2000000000, "279037")]
    public void A_code_is_the_six_digits_RFC_6238_gives_for_the_time(long unixSeconds, string expected)
    {
        long step = AuthenticatorSecret.StepAt(DateTimeOffset.FromUnixTimeSeconds(unixSeconds));

        Assert.Equal(expected, RFC_SECRET.CodeAt(step));
    }

    [Fact]
    public void The_code_of_this_30_second_step_matches()
    {
        long? step = RFC_SECRET.MatchingStep("287082", AT_59_SECONDS);

        Assert.Equal(1, step);
    }

    [Theory]
    [InlineData("287 082")]
    [InlineData(" 28 70 82 ")]
    [InlineData("287\u00a0082")]
    public void White_space_anywhere_in_a_code_is_ignored(string typed) => Assert.Equal(1, RFC_SECRET.MatchingStep(typed, AT_59_SECONDS));

    [Theory]
    [InlineData(29, "755224")]
    [InlineData(89, "359152")]
    public void The_codes_of_the_steps_just_before_and_after_match_for_clock_drift(long unixSeconds, string neighbour)
    {
        long? step = RFC_SECRET.MatchingStep(neighbour, AT_59_SECONDS);

        Assert.Equal(AuthenticatorSecret.StepAt(DateTimeOffset.FromUnixTimeSeconds(unixSeconds)), step);
    }

    [Fact]
    public void A_code_two_steps_away_does_not_match()
    {
        long twoStepsOn = AuthenticatorSecret.StepAt(AT_59_SECONDS) + 2;

        Assert.Null(RFC_SECRET.MatchingStep(RFC_SECRET.CodeAt(twoStepsOn), AT_59_SECONDS));
    }

    [Theory]
    [InlineData("")]
    [InlineData("28708")]
    [InlineData("2870820")]
    [InlineData("28708a")]
    [InlineData("000000")]
    public void A_code_that_is_not_six_matching_digits_does_not_match(string code)
    {
        Assert.Null(RFC_SECRET.MatchingStep(code, AT_59_SECONDS));
    }

    [Fact]
    public void An_address_holds_a_name_of_30_characters_whole_and_only_the_start_of_a_longer_one()
    {
        string name = new('ن', 30);

        Assert.EndsWith($"&issuer={Uri.EscapeDataString(name)}", RFC_SECRET.AddressFor(name, "huda@alnoor.example"), StringComparison.Ordinal);
        Assert.Equal(RFC_SECRET.AddressFor(name + "ور", "huda@alnoor.example"), RFC_SECRET.AddressFor(name + "س", "huda@alnoor.example"));
        Assert.EndsWith($"&issuer={Uri.EscapeDataString(name + "…")}", RFC_SECRET.AddressFor(name + "س", "huda@alnoor.example"), StringComparison.Ordinal);
    }

    [Fact]
    public void A_new_secret_is_a_valid_random_secret()
    {
        AuthenticatorSecret secret = AuthenticatorSecret.Create();

        Assert.True(AuthenticatorSecret.IsValid(secret.Text));
        Assert.NotEqual(secret, AuthenticatorSecret.Create());
    }

    [Theory]
    [InlineData("")]
    [InlineData("GEZDGNBV")]
    [InlineData("not base32 at all, but long enough to be a secret!!")]
    public void A_secret_that_is_not_20_bytes_of_Base32_is_not_valid(string secret)
    {
        Assert.False(AuthenticatorSecret.IsValid(secret));
    }
}
