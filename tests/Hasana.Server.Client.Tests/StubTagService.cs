using Hasana.Application.Refusals;
using Hasana.Application.Tasks;

namespace Hasana.Server.Client.Tests;

/// <summary>An <see cref="ITagService" /> that offers the tags the test sets and records the changes.</summary>
internal sealed class StubTagService : ITagService
{
    /// <summary>What every change refuses with, or null to accept it.</summary>
    public Refusal? Refusal { get; set; }

    public List<TagSummary> Tags { get; } = new() { new TagSummary(1, "Urgent"), new TagSummary(2, "Hero art") };

    public List<AddTagForm> Added { get; } = new();

    public List<RemoveTagForm> Removed { get; } = new();

    public Task<IReadOnlyList<TagSummary>> GetTagsAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<TagSummary>>(Tags.ToList());

    public Task AddTagAsync(AddTagForm form, CancellationToken cancellationToken)
    {
        RefuseIfSet();
        Added.Add(new AddTagForm { TaskId = form.TaskId, Name = form.Name });
        return Task.CompletedTask;
    }

    public Task RemoveTagAsync(RemoveTagForm form, CancellationToken cancellationToken)
    {
        RefuseIfSet();
        Removed.Add(new RemoveTagForm { TaskId = form.TaskId, TagId = form.TagId });
        return Task.CompletedTask;
    }

    private void RefuseIfSet()
    {
        if (Refusal is { } refusal)
            throw new RefusedException(refusal);
    }
}
