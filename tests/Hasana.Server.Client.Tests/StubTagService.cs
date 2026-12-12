using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;

namespace Hasana.Server.Client.Tests;

/// <summary>An <see cref="ITagService" /> that offers the tags the test sets and records the changes.</summary>
internal sealed class StubTagService : ITagService
{
    /// <summary>What every change refuses with, or null to accept it.</summary>
    public Refusal? Refusal { get; set; }

    public TaskTagChoices Choices { get; set; } = new(
        [new TagSummary(2, "Hero art", TagColour.Red), new TagSummary(1, "Urgent", TagColour.Blue)], new TagProject(9, "Ideas"));

    public List<ProjectTagView> ProjectTags { get; } = new();

    public List<TaskTagQuery> Queries { get; } = new();

    public List<AddTagForm> Added { get; } = new();

    public List<NewTaskTagForm> AddedNew { get; } = new();

    public List<RemoveTagForm> Removed { get; } = new();

    public List<NewProjectTagForm> Created { get; } = new();

    public List<EditTagForm> Edits { get; } = new();

    public List<ProjectTagForm> Unlisted { get; } = new();

    public Task<IReadOnlyList<ProjectTagView>> GetProjectTagsAsync(long projectId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<ProjectTagView>>(ProjectTags.ToList());

    public Task<TaskTagChoices> GetTaskTagChoicesAsync(TaskTagQuery query, CancellationToken cancellationToken)
    {
        Queries.Add(query);
        return Task.FromResult(Choices);
    }

    public Task CreateTagAsync(NewProjectTagForm form, CancellationToken cancellationToken) =>
        Record(Created, new NewProjectTagForm { ProjectId = form.ProjectId, Name = form.Name });

    public Task EditTagAsync(EditTagForm form, CancellationToken cancellationToken) =>
        Record(Edits, new EditTagForm { TagId = form.TagId, Name = form.Name, Colour = form.Colour });

    public Task RemoveProjectTagAsync(ProjectTagForm form, CancellationToken cancellationToken) => Record(Unlisted, form);

    public Task AddTagAsync(AddTagForm form, CancellationToken cancellationToken) => Record(Added, form);

    public Task AddNewTagAsync(NewTaskTagForm form, CancellationToken cancellationToken) =>
        Record(AddedNew, new NewTaskTagForm { TaskId = form.TaskId, OpenedFromProjectId = form.OpenedFromProjectId, Name = form.Name });

    public Task RemoveTagAsync(RemoveTagForm form, CancellationToken cancellationToken) => Record(Removed, form);

    private Task Record<T>(List<T> changes, T change)
    {
        if (Refusal is { } refusal)
            throw new RefusedException(refusal);

        changes.Add(change);
        return Task.CompletedTask;
    }
}
