namespace Hasana.Infrastructure.Import;

/// <summary>Finds who signs off the rows of the Asana project mapping.</summary>
internal interface IMappingSigners
{
    /// <summary>
    ///     The active leads of each team of <paramref name="teamIds" />, or while it has none those of the nearest team above with one, else every active
    ///     workspace admin.
    /// </summary>
    Task<Dictionary<long, MappingSigner>> ReadAsync(IReadOnlyCollection<long> teamIds, CancellationToken cancellationToken);
}
