using Hasana.Application.Refusals;
using Hasana.RemoteService;

namespace Hasana.Application.Filtering;

[RemoteService]
public interface ITaskFilterService
{
    /// <summary>
    ///     What the filter builder offers. Inside the project with <paramref name="projectId" />: its sections, and the tags and Custom
    ///     fields on its lists. With null, those of every project the caller may read, Custom fields of one name, case ignored, and
    ///     kind as one. Refuses with <see cref="Refusal.UnknownProject" />.
    /// </summary>
    Task<FilterChoices> GetChoicesAsync(long? projectId, CancellationToken cancellationToken);
}
