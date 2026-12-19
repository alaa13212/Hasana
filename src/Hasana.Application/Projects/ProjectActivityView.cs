using Hasana.Application.People;
using Hasana.Domain.Projects;

namespace Hasana.Application.Projects;

/// <summary>One entry of a project's activity history, with who made the change.</summary>
/// <param name="FromVisibility">The Visibility before and <paramref name="ToVisibility" /> the one after, for a Visibility change.</param>
/// <param name="RevisionId">The id to ask <see cref="IProjectOverviewService.GetDescriptionChangesAsync" /> by, for a description change.</param>
public sealed record ProjectActivityView(PersonSummary Actor, DateTimeOffset At, ProjectActivityKind Kind, ProjectVisibility? FromVisibility, ProjectVisibility? ToVisibility, long? RevisionId = null);
