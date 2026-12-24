using Hasana.Application.Palette;
using Hasana.Domain.Comments;
using Hasana.Domain.Extensions;
using Hasana.Server.Client.Browser;

namespace Hasana.Server.Client.Navigation;

internal sealed class RecentItems(IBrowserStorage storage) : IRecentItems, IDisposable
{
    private const string KEY = "hasana.recent.";
    private const char SEPARATOR = ' ';

    private readonly SemaphoreSlim _adding = new(1, 1);

    public async Task<IReadOnlyList<MentionLink>> ReadAsync(long personId)
    {
        List<MentionLink> opened = new();
        foreach (string address in (await storage.GetAsync(KeyOf(personId)) ?? string.Empty).Split(SEPARATOR, StringSplitOptions.RemoveEmptyEntries))
        {
            if (MentionLink.TryParse(address, out MentionLink link))
                opened.Add(link);
        }

        return opened.Take(PaletteForm.MAX_RECENT_COUNT).ToList();
    }

    public async Task AddAsync(long personId, MentionLink opened)
    {
        await _adding.WaitAsync();
        try
        {
            IEnumerable<MentionLink> others = (await ReadAsync(personId)).Where(link => link != opened);
            await storage.SetAsync(KeyOf(personId), string.Join(SEPARATOR, others.Prepend(opened).Take(PaletteForm.MAX_RECENT_COUNT).Select(link => link.ToAddress())));
        }
        finally
        {
            _adding.Release();
        }
    }

    public void Dispose() => _adding.Dispose();

    private static string KeyOf(long personId) => KEY + personId.ToInvariantString();
}
