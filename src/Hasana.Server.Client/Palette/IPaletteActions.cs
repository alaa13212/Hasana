using Hasana.Application.SignIn;
using Hasana.Server.Client.Shortcuts;

namespace Hasana.Server.Client.Palette;

/// <summary>What the Command palette does beyond going somewhere, as far as the person's rights allow.</summary>
public interface IPaletteActions
{
    /// <summary>The actions known at once on what is selected, open or highlighted, with those of its tasks awaited while they are still to be read.</summary>
    IReadOnlyList<PaletteGroup> ListActs();

    /// <summary>Reads the actions that everything selected allows, else those on the task that is open or highlighted, or leaves them out when the task is refused, then those on the project whose page is open.</summary>
    Task<IReadOnlyList<PaletteGroup>> ReadActsAsync(long personId);

    /// <summary>What is known at once of the actions on what is selected of <paramref name="rows" />, else on the highlighted one, for <paramref name="reader" />, with the others awaited unless the row tells them all.</summary>
    PaletteGroup ListActsOn(IMenuRows rows, SignedInPerson? reader);

    /// <summary>Reads the actions that what is selected of <paramref name="rows" /> allows, else the highlighted one; the row's own are left when its task is refused.</summary>
    Task<PaletteGroup> ReadActsOnAsync(IMenuRows rows, long? personId);

    /// <summary>Reads what the person may create.</summary>
    Task<IReadOnlyList<PaletteEntry>> ReadCreatesAsync(CancellationToken cancellationToken);
}
