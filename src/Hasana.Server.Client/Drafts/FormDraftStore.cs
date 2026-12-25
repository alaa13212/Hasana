using System.Text.Json;
using Hasana.Application.Drafts;
using Hasana.Application.Forms;

namespace Hasana.Server.Client.Drafts;

/// <summary>The draft of <paramref name="form" />.</summary>
internal sealed class FormDraftStore(IFormDraftService drafts, OpenFormView form) : IDraftStore<SaveFormDraftForm, FormDraftView>
{
    /// <summary>What <paramref name="answers" /> hold.</summary>
    public static string PrintOf(IReadOnlyList<SubmittedAnswer> answers) => JsonSerializer.Serialize(answers);

    public async Task<FormDraftView?> ReadAsync() => (await drafts.GetFormDraftAsync(form.Key, CancellationToken.None)).Draft;

    public Task<long> SaveAsync(SaveFormDraftForm save, long baseVersion)
    {
        save.BaseVersion = baseVersion;
        return drafts.SaveFormDraftAsync(save, CancellationToken.None);
    }

    public Task DiscardAsync() => drafts.DiscardFormDraftAsync(form.Id, CancellationToken.None);

    public string PrintOf(SaveFormDraftForm save) => PrintOf(save.Answers);

    public FormDraftView Holding(FormDraftView draft, SaveFormDraftForm save) => draft.Holding(save.Answers);
}
