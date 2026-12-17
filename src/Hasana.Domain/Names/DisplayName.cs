namespace Hasana.Domain.Names;

/// <summary>The rule for a name a person types for someone or something, such as a person's or the organisation's name.</summary>
public static class DisplayName
{
    public const int MAX_LENGTH = 200;

    /// <summary>
    ///     Whether <paramref name="name" /> is not blank and, trimmed, at most <see cref="MAX_LENGTH" /> characters with no
    ///     control character, such as a line break.
    /// </summary>
    public static bool IsValid(string name) => name.Trim() is { Length: > 0 and <= MAX_LENGTH } trimmed && !trimmed.Any(char.IsControl);
}
