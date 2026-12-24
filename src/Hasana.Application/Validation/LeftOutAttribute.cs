using Hasana.Application.Refusals;

namespace Hasana.Application.Validation;

/// <summary>There is no answer; a property may have several, each with its own condition.</summary>
[AttributeUsage(AttributeTargets.Property, AllowMultiple = true)]
public sealed class LeftOutAttribute(Refusal refusal) : RefusalAttributeBase(refusal)
{
    public override bool IsValid(object? value) => value is null;
}
