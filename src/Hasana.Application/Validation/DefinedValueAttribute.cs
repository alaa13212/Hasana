using Hasana.Application.Refusals;

namespace Hasana.Application.Validation;

/// <summary>The answer is one of its enum's named values, or none when the enum is optional, and not the one excepted.</summary>
public sealed class DefinedValueAttribute(Refusal refusal) : RefusalAttributeBase(refusal)
{
    /// <summary>The named value the answer may not be; null for none.</summary>
    public object? Except { get; init; }

    public override bool IsValid(object? value) => value is null || value is Enum named && Enum.IsDefined(named.GetType(), named) && !named.Equals(Except);
}
