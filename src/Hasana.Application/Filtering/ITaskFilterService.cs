using Hasana.Application.Refusals;
using Hasana.RemoteService;

namespace Hasana.Application.Filtering;

[RemoteService]
public interface ITaskFilterService
{
    /// <summary>
    ///     What the filter builder offers. Inside the project with <paramref name="projectId" />: its sections, the tags and Custom
    ///     fields on its lists, and who has to do with it. With null, those of every project the caller may read, Custom fields of one name, case ignored, and
    ///     kind as one, and the projects they may read, archived ones marked. With either, the people, the teams, and every Form the caller may see named, whichever project it is in. Refuses with <see cref="Refusal.UnknownProject" />.
    /// </summary>
    Task<FilterChoices> GetChoicesAsync(long? projectId, CancellationToken cancellationToken);

    /// <summary>
    ///     <paramref name="filter" /> with each condition that names something that is gone marked <see cref="FilterCondition.IsUnavailable" />,
    ///     such as a deactivated person a deleted Form or a Tag off the list of the project with <paramref name="projectId" />, or that the caller may not read, and the others not. Refuses with
    ///     <see cref="Refusal.UnknownProject" /> or <see cref="Refusal.InvalidFilter" />.
    /// </summary>
    Task<FilterGroup?> MarkUnavailableAsync(FilterGroup? filter, long? projectId, CancellationToken cancellationToken);

    /// <summary>
    ///     How many tasks the page of <paramref name="form" /> would show with each value of the field alone in that field, under the rest of the filter; <see cref="FilterValueCounts.Unknown" /> when counting takes too long.
    ///     Refuses with <see cref="Refusal.UnknownProject" />, or with <see cref="Refusal.InvalidFilter" /> for a field whose values are not counted.
    /// </summary>
    Task<FilterValueCounts> CountValuesAsync(ValueCountForm form, CancellationToken cancellationToken);
}
