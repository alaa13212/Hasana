namespace Hasana.Infrastructure.Import;

/// <summary>Settles whom an imported portfolio or goal is shared with.</summary>
internal interface IImportShares
{
    /// <summary>The <paramref name="shares" /> with the people they name, whose rows are held until the open transaction ends.</summary>
    Task<HeldShares> HoldAsync(AsanaShares shares, CancellationToken cancellationToken);

    /// <summary>
    ///     The ids of the people among <paramref name="shares" /> to add to <paramref name="target" /> as its members: when it is private, each who may not change it anyway. Reports the editing or, for
    ///     an Asana team that became another Hasana team than the one it goes to, or none, the access lost.
    /// </summary>
    Task<IReadOnlyList<long>> SettleAsync(HeldShares shares, ShareTarget target, CancellationToken cancellationToken);
}
