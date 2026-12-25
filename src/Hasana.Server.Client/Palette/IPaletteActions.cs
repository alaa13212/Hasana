namespace Hasana.Server.Client.Palette;

/// <summary>What the Command palette does beyond going somewhere, as far as the person's rights allow.</summary>
public interface IPaletteActions
{
    /// <summary>Reads the actions on the task that is open or highlighted, then those on the project whose page is open.</summary>
    Task<IReadOnlyList<PaletteGroup>> ReadActsAsync(long personId);

    /// <summary>Reads what the person may create.</summary>
    Task<IReadOnlyList<PaletteEntry>> ReadCreatesAsync(CancellationToken cancellationToken);
}
