namespace Hasana.Infrastructure.Import;

/// <summary>Tells which Hasana team an Asana team became.</summary>
internal interface IAsanaTeams
{
    /// <summary>
    ///     The id of the Hasana team each of the Asana teams named <paramref name="names" /> became, by that name: the one most of its crawled projects go to, or, when none goes to any or teams tie,
    ///     the one whose name matches best; those that match none are left out.
    /// </summary>
    Task<IReadOnlyDictionary<string, long>> ReadAsync(IReadOnlyCollection<string> names, CancellationToken cancellationToken);
}
