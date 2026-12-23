using Hasana.Application.Filtering;

namespace Hasana.Server.Client.Components;

/// <summary>
///     What every group and condition of the filter builder offers: the values to pick from, whether the page shows one project, and what the
///     filter narrows.
/// </summary>
public sealed record FilterEditorSetup(FilterChoices Choices, bool IsInProject, FilterOf Of = FilterOf.Tasks);
