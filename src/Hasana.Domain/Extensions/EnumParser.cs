namespace Hasana.Domain.Extensions;

public static class EnumParser
{
    /// <summary>The value of <typeparamref name="T" /> that <paramref name="text" /> names, case ignored; null for none and for a number that is no value.</summary>
    public static T? ReadDefined<T>(string? text) where T : struct, Enum => Enum.TryParse(text, true, out T parsed) && Enum.IsDefined(parsed) ? parsed : null;
}
