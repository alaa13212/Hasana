namespace Hasana.Infrastructure.Import;

/// <summary>Makes the people the import needs from the People table; the people it makes stay whatever becomes of the import.</summary>
internal interface IImportPeople
{
    /// <summary>
    ///     The id of the person each Asana user is: the one they joined before, else the person with the same email, else a new one that arrives as the People table says, deactivated and
    ///     by a made-up address when Asana gave no valid email or does not list the user.
    /// </summary>
    Task<IReadOnlyDictionary<string, long>> EnsureAsync(IReadOnlyCollection<AsanaPerson> people, CancellationToken cancellationToken);

    /// <summary>The ids of those of <paramref name="people" /> whom Asana lists among its users, found or made as <see cref="EnsureAsync" /> does; the others are left out.</summary>
    Task<IReadOnlyDictionary<string, long>> EnsureListedAsync(IReadOnlyCollection<AsanaPerson> people, CancellationToken cancellationToken);

    /// <summary>The id of the person the Asana user is, as <see cref="EnsureAsync" /> finds it; null while there is none, whom it does not make.</summary>
    Task<long?> FindAsync(AsanaPerson person, CancellationToken cancellationToken);
}
