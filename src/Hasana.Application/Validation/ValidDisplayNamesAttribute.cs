using Hasana.Application.Refusals;
using Hasana.Domain;
using Hasana.Domain.Names;

namespace Hasana.Application.Validation;

/// <summary>The answer is a list of names, or of named items, whose names are each valid display names.</summary>
public sealed class ValidDisplayNamesAttribute(Refusal refusal) : RefusalAttributeBase(refusal)
{
    public override bool IsValid(object? value) => value switch
    {
        IEnumerable<string> names => names.All(DisplayName.IsValid),
        IEnumerable<INamed> items => items.All(item => DisplayName.IsValid(item.Name)),
        _ => false,
    };
}
