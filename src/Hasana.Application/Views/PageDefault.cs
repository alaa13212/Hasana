namespace Hasana.Application.Views;

/// <summary>A page's default and whether the caller may save it.</summary>
/// <param name="View">The default; null while the page has none.</param>
/// <param name="CanSave">Whether the caller may save the default of the page: whoever may change the project, those who triage the Intake, or the caller's own My Tasks and Inbox.</param>
public sealed record PageDefault(SavedViewSummary? View, bool CanSave);
