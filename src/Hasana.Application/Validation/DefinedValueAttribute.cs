using System.Globalization;
using Hasana.Application.Refusals;

namespace Hasana.Application.Validation;

/// <summary>The answer is one of its enum's named values, any of them together when the enum is of flags, or none when the enum is optional.</summary>
public sealed class DefinedValueAttribute(Refusal refusal) : RefusalAttributeBase(refusal)
{
    public override bool IsValid(object? value) => value is null || value is Enum named && (Enum.IsDefined(named.GetType(), named) || IsOfFlags(named));

    /// <summary>Whether <paramref name="value" /> is made of named flags alone.</summary>
    private static bool IsOfFlags(Enum value) => value.GetType().IsDefined(typeof(FlagsAttribute), inherit: false) && !long.TryParse(value.ToString(), CultureInfo.InvariantCulture, out _);
}
