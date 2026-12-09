namespace Hasana.Domain.Names;

/// <summary>The rule for a name a person types for someone or something, such as a person's or the organisation's name.</summary>
public static class DisplayName
{
    public const int MAX_LENGTH = 200;

    /// <summary>Whether <paramref name="name" /> is not blank and, trimmed, at most <see cref="MAX_LENGTH" /> characters.</summary>
    public static bool IsValid(string name) => !string.IsNullOrWhiteSpace(name) && name.Trim().Length <= MAX_LENGTH;
}
