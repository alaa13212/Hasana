using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Views;

namespace Hasana.Application.Views;

/// <summary>What renaming a shared view asks.</summary>
public sealed class RenameViewForm : ViewReference
{
    [RequiredText(Refusal.InvalidViewName, SavedView.MAX_NAME_LENGTH)]
    public string Name { get; set; } = string.Empty;
}
