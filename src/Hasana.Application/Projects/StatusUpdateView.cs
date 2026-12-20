using Hasana.Domain.Projects;

namespace Hasana.Application.Projects;

/// <summary>A Status update in full; its Markdown parts are empty unless <c>CanEdit</c>, and <c>Progress</c> is null for none.</summary>
public sealed record StatusUpdateView(StatusUpdateSummary Summary, long ProjectId, bool CanEdit, string CurrentProgress, string CurrentProgressHtml, string NextSteps, string NextStepsHtml, ProgressSnapshot? Progress);
