using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Tasks;

/// <summary>What renaming and recolouring a tag asks.</summary>
public sealed class EditTagForm
{
    public long TagId { get; set; }

    [ValidDisplayName(Refusal.MissingTagName)]
    public string Name { get; set; } = string.Empty;

    [DefinedValue(Refusal.UnknownTagColour)]
    public TagColour Colour { get; set; }
}
