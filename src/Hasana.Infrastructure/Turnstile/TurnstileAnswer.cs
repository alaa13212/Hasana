namespace Hasana.Infrastructure.Turnstile;

/// <summary>What Cloudflare says of one check of a visitor.</summary>
internal enum TurnstileAnswer
{
    Passed,

    /// <summary>It knows the secret, and the visitor did not pass.</summary>
    NotPassed,

    /// <summary>It refuses the secret.</summary>
    KeysRefused,

    /// <summary>It gave no answer to go by.</summary>
    Unreachable,
}
