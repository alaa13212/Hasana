using Hasana.Application.Filtering;
using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Application.Views;
using Hasana.Domain;
using Hasana.Domain.Views;

namespace Hasana.Application.ProjectTemplates;

/// <summary>A Named view of a project template: its name, whether it is the default and what it holds.</summary>
public sealed class TemplateViewForm : INamed
{
    [RequiredText(Refusal.InvalidViewName, SavedView.MAX_NAME_LENGTH)]
    public string Name { get; set; } = string.Empty;

    /// <summary>Whether a project made from the template opens on this view, its layout being the tab that opens.</summary>
    public bool IsDefault { get; set; }

    /// <summary>What the view holds; a condition on a section names a section of the template.</summary>
    public SavedViewSettings Settings { get; set; } = new();

    long INamed.Id => 0;

    /// <summary>The answers that keep <paramref name="view" /> as it is, its conditions as <paramref name="where" />.</summary>
    public static TemplateViewForm From(SavedView view, FilterGroup? where) => new() { Name = view.Name, IsDefault = view.IsDefault, Settings = SavedViewSettings.From(view, where) };
}
