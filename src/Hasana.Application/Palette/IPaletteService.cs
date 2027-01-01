using Hasana.Application.Refusals;
using Hasana.RemoteService;

namespace Hasana.Application.Palette;

/// <summary>What the Command palette finds beside the pages everyone has.</summary>
[RemoteService]
public interface IPaletteService
{
    /// <summary>
    ///     With words, the first few of each kind that has all of them that a search looks for in its name, in the order of <see cref="PaletteRank" />, the task whose number is typed, such as 118 or #118, first among the tasks; without, what was opened last, then the caller's Intakes and
    ///     saved searches. Leaves out what the caller may not read, deleted items, deactivated people and Forms
    ///     that take no answers; an Offered form is found whether or not the caller may read its project. Refuses with <see cref="Refusal.SearchTooLong" />.
    /// </summary>
    [SecretAnswer]
    Task<IReadOnlyList<PaletteItem>> FindAsync(PaletteForm form, CancellationToken cancellationToken);
}
