using Hasana.Application.Refusals;

namespace Hasana.Application.Validation;

/// <summary>The answer is a list of texts, each as <see cref="RequiredTextAttribute" /> asks; an empty one is fine.</summary>
public sealed class RequiredTextsAttribute(Refusal refusal, int maxLength) : RefusalAttributeBase(refusal)
{
    private readonly RequiredTextAttribute _each = new(refusal, maxLength);

    public override bool IsValid(object? value) => value is IEnumerable<string> texts && texts.All(_each.IsValid);
}
