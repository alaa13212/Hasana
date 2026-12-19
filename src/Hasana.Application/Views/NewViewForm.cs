using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Views;

namespace Hasana.Application.Views;

/// <summary>What making a shared view asks: the page, the name and what the page holds now.</summary>
public sealed class NewViewForm
{
    public SavedViewTarget Target { get; set; } = new();

    [RequiredText(Refusal.InvalidViewName, SavedView.MAX_NAME_LENGTH)]
    public string Name { get; set; } = string.Empty;

    public SavedViewSettings Settings { get; set; } = new();
}
