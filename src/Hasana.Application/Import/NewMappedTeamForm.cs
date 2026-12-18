using Hasana.Application.Refusals;
using Hasana.Application.Validation;

namespace Hasana.Application.Import;

/// <summary>The unmatched Asana team to make a Hasana team for.</summary>
public sealed class NewMappedTeamForm
{
    [NotBlank(Refusal.UnknownAsanaTeam)]
    public string AsanaTeamName { get; set; } = string.Empty;
}
