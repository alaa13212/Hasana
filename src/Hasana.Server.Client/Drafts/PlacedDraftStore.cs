using System.Text.Json;
using Hasana.Application.Drafts;
using Hasana.Domain.Drafts;

namespace Hasana.Server.Client.Drafts;

/// <summary>The draft in <paramref name="place" />.</summary>
internal sealed class PlacedDraftStore(IDraftService drafts, DraftPlace place) : IDraftStore<SaveDraftForm, DraftView>
{
    public async Task<DraftView?> ReadAsync() => (await drafts.GetDraftAsync(place, CancellationToken.None)).Draft;

    public Task<long> SaveAsync(SaveDraftForm form, long baseVersion)
    {
        form.BaseVersion = baseVersion;
        return drafts.SaveDraftAsync(form, CancellationToken.None);
    }

    public Task DiscardAsync() => drafts.DiscardDraftAsync(place, CancellationToken.None);

    public string PrintOf(SaveDraftForm form) => JsonSerializer.Serialize((object?[])[form.Text, form.Update, form.AttachmentIds, form.Links.Select(link => new[] { link.Url, link.Name })]);

    public DraftView Holding(DraftView draft, SaveDraftForm form) => draft.Holding(form);
}
