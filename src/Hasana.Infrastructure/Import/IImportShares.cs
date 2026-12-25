namespace Hasana.Infrastructure.Import;

/// <summary>Settles whom an imported portfolio or goal is shared with.</summary>
internal interface IImportShares
{
    /// <summary>The <paramref name="shares" /> with the people they name, whose rows are held until the open transaction ends.</summary>
    Task<IReadOnlyList<HeldShare>> HoldAsync(IReadOnlyList<AsanaShare> shares, CancellationToken cancellationToken);

    /// <summary>
    ///     The ids of the people among <paramref name="shares" /> to add to <paramref name="target" /> as its members: when it is private, each who may not change it anyway. Reports the editing or, for
    ///     an Asana team other than the one its team became, the access lost.
    /// </summary>
    Task<IReadOnlyList<long>> SettleAsync(IReadOnlyList<HeldShare> shares, ShareTarget target, CancellationToken cancellationToken);
}
