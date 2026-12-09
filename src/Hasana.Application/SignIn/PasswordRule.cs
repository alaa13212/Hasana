namespace Hasana.Application.SignIn;

/// <summary>The one rule a password account's password meets: a minimum length, with no composition rules.</summary>
public static class PasswordRule
{
    /// <summary>The fewest characters a password has, counting each Unicode character once.</summary>
    public const int MIN_LENGTH = 14;

    public static bool IsLongEnough(string password) => password.EnumerateRunes().Count() >= MIN_LENGTH;
}
