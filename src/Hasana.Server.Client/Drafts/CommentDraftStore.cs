using System.Text.Json;
using Hasana.Application.Drafts;

namespace Hasana.Server.Client.Drafts;

/// <summary>The draft of the comment on the task with <paramref name="taskId" />.</summary>
internal sealed class CommentDraftStore(IDraftService drafts, long taskId) : IDraftStore<SaveDraftForm, DraftView>
{
    public async Task<DraftView?> ReadAsync() => (await drafts.GetDraftAsync(taskId, CancellationToken.None)).Draft;

    public Task<long> SaveAsync(SaveDraftForm form, long baseVersion)
    {
        form.BaseVersion = baseVersion;
        return drafts.SaveDraftAsync(form, CancellationToken.None);
    }

    public Task DiscardAsync() => drafts.DiscardDraftAsync(taskId, CancellationToken.None);

    public string PrintOf(SaveDraftForm form) => JsonSerializer.Serialize((object[])[form.Text, form.AttachmentIds, form.Links.Select(link => new[] { link.Url, link.Name })]);

    public DraftView Holding(DraftView draft, SaveDraftForm form) => draft.Holding(form.Text);
}
