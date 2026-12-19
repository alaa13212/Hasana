using Hasana.Application.Refusals;
using Hasana.Application.Validation;

namespace Hasana.Application.MyWork;

/// <summary>What adding a section to one's own My Tasks asks: its name.</summary>
public sealed class NewMyTaskSectionForm
{
    [ValidDisplayName(Refusal.MissingSectionName)]
    public string Name { get; set; } = string.Empty;
}
