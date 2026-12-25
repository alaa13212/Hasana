namespace Hasana.Infrastructure.Import;

/// <summary>The shares of a portfolio or goal with the people they name, whose rows are held: its owner's, null for none, and the others.</summary>
internal sealed record HeldShares(HeldShare? Owner, IReadOnlyList<HeldShare> Others)
{
    /// <summary>Every share, the owner's first.</summary>
    public IEnumerable<HeldShare> All => Owner is { } owner ? Others.Prepend(owner) : Others;
}
