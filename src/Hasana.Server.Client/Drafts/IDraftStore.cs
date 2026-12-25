using Hasana.Application.Drafts;

namespace Hasana.Server.Client.Drafts;

/// <summary>Where the server keeps one draft of the person: what saving it asks, and how it reads.</summary>
public interface IDraftStore<TForm, TView> where TView : class, IKeptDraft
{
    /// <summary>The draft; null when there is none.</summary>
    Task<TView?> ReadAsync();

    /// <summary>Keeps <paramref name="form" /> as the draft, a change of its version <paramref name="baseVersion" />, and answers the version it stands at; 0 for none.</summary>
    Task<long> SaveAsync(TForm form, long baseVersion);

    /// <summary>Throws the draft away.</summary>
    Task DiscardAsync();

    /// <summary>What <paramref name="form" /> holds, the same words for the same draft.</summary>
    string PrintOf(TForm form);

    /// <summary><paramref name="draft" /> with what <paramref name="form" />, the same version of it, holds typed.</summary>
    TView Holding(TView draft, TForm form);
}
