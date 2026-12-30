using Hasana.Application.Filtering;
using Hasana.Application.Refusals;
using Hasana.Application.Rules;
using Hasana.Application.Search;
using Hasana.Domain.ProjectTemplates;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Rules;

/// <summary>Tests tasks against the conditions of Rules, and checks the conditions a Rule is given.</summary>
internal interface IRuleConditions
{
    /// <summary>
    ///     What <paramref name="rule" />, read with its actions, does with the task with <paramref name="taskId" /> as it is now, read with the rights of the Actor at hand; null when the task does
    ///     not pass the Rule's own conditions, and when a condition, one of any Branch included, names something that is gone or cannot be read, which is logged.
    /// </summary>
    Task<ChosenRoute?> ChooseRouteAsync(Rule rule, long taskId, CancellationToken cancellationToken);

    /// <summary>As <see cref="ChooseRouteAsync" /> with the rights <paramref name="reading" /> says, and why there is no route when there is none.</summary>
    Task<FoundRouteBase> FindRouteAsync(Rule rule, RouteReading reading, CancellationToken cancellationToken);

    /// <summary>
    ///     The tasks a Rule within <paramref name="bounds" /> can be about, whoever may read them: those its project lists, closed ones too, those that wait in its Intake, or those on its person's
    ///     My Tasks but for the ones a Rule gave them, unless other Rules set it off. Subtasks are among them only if it runs on those.
    /// </summary>
    Task<IQueryable<TaskItem>> TasksWithinAsync(IRuleTaskBounds bounds, CancellationToken cancellationToken);

    /// <summary>
    ///     Has <paramref name="conditions" /> of a Rule of <paramref name="holder" /> keep the ids of the Custom fields and options they name and call those what they are called now, or for an Intake
    ///     go by their names alone, and marks each condition that names something gone or a Template role; refuses with <see cref="Refusal.InvalidFilter" /> conditions that cannot be run.
    /// </summary>
    Task FollowAsync(FilterGroup? conditions, RuleHolder holder, CancellationToken cancellationToken);

    /// <summary>As <see cref="FollowAsync(FilterGroup?, RuleHolder, CancellationToken)" /> for several Rules at once.</summary>
    Task FollowAsync(IReadOnlyCollection<FilterGroup> conditions, RuleHolder holder, CancellationToken cancellationToken);

    /// <summary>
    ///     Has each of <paramref name="conditions" /> of saved Rules of an Intake or of their runs, by the id of the Rule, that is on a Custom field of projects the caller may not read say nothing of it, as
    ///     <see cref="FilterCondition.Hide" /> does. A field that is gone or renamed is of the projects that had it.
    /// </summary>
    Task HideAsync(IReadOnlyDictionary<long, FilterGroup> conditions, CancellationToken cancellationToken);

    /// <summary>How many open tasks a Rule of <paramref name="wanted" /> would be about now, for an Intake those that wait there, counting those the caller may read; null when a condition names something that is gone or the caller may not read.</summary>
    Task<int?> CountOpenAsync(RuleMatchForm wanted, CancellationToken cancellationToken);

    /// <summary>
    ///     Refuses with <see cref="Refusal.IncompleteRule" /> any of <paramref name="conditions" /> of a Rule of <paramref name="holder" /> with something left to choose, and with <see cref="Refusal.InvalidFilter" /> those that ask for the reader, or
    ///     name a Template role, or something that is gone or the caller may not read. Holds the Custom fields that those of an Intake ask for by name until the open transaction ends.
    /// </summary>
    Task RequireKnownAsync(IReadOnlyCollection<FilterGroup> conditions, RuleHolder holder, CancellationToken cancellationToken);

    /// <summary>
    ///     As <see cref="FollowAsync(FilterGroup?, RuleHolder, CancellationToken)" /> for a Rule of <paramref name="template" />, read with its setup, whose conditions may name its Template
    ///     roles: only one it no longer has marks a condition.
    /// </summary>
    Task FollowInTemplateAsync(FilterGroup? conditions, ProjectTemplate template, CancellationToken cancellationToken);

    /// <summary>As <see cref="FollowInTemplateAsync(FilterGroup?, ProjectTemplate, CancellationToken)" /> for several Rules of the template at once.</summary>
    Task FollowInTemplateAsync(IReadOnlyCollection<FilterGroup> conditions, ProjectTemplate template, CancellationToken cancellationToken);

    /// <summary>
    ///     As <see cref="RequireKnownAsync" /> for the followed conditions of a Rule of <paramref name="template" />, read with its setup, which may name its Template roles: only one it no
    ///     longer has is refused.
    /// </summary>
    Task RequireKnownInTemplateAsync(IReadOnlyCollection<FilterGroup> conditions, ProjectTemplate template, CancellationToken cancellationToken);

    /// <summary>What <paramref name="conditions" /> of Rules of <paramref name="template" />, read with its setup, name, as far as the caller may see it.</summary>
    Task<SearchNames> NameInTemplateAsync(FilterGroup conditions, ProjectTemplate template, CancellationToken cancellationToken);
}
