using Hasana.Application.Refusals;
using Hasana.RemoteService;

namespace Hasana.Application.Tasks;

[RemoteService]
public interface ITagService
{
    /// <summary>Every tag of the workspace, ordered by name.</summary>
    Task<IReadOnlyList<TagSummary>> GetTagsAsync(CancellationToken cancellationToken);

    /// <summary>
    ///     Puts a tag on a task, making the tag when the workspace has none by that name, ignoring case; tagging twice changes nothing.
    ///     Under the rule of editing the task; refuses with <see cref="Refusal.MissingTagName" />.
    /// </summary>
    Task AddTagAsync(AddTagForm form, CancellationToken cancellationToken);

    /// <summary>Takes a tag off a task, under the same rule as <see cref="AddTagAsync" />; refuses with <see cref="Refusal.UnknownTag" />.</summary>
    Task RemoveTagAsync(RemoveTagForm form, CancellationToken cancellationToken);
}
