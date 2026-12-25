namespace Hasana.Application.Reports;

/// <summary>Whom a row of a reviewer table is about.</summary>
/// <param name="Id">The id of the person or team; null for the other kinds.</param>
/// <param name="Name">The name of the person or team; null for the other kinds.</param>
public readonly record struct Reviewer(ReviewerKind Kind, long? Id, string? Name)
{
    /// <summary>Whom the ask of <paramref name="asked" /> was made of, by name also when they are a Former member; null when the reader may not see their figures.</summary>
    public static Reviewer? NamedFrom(ReviewerReadout asked)
    {
        if (asked.Askee.PersonId is null)
            return From(asked);

        return asked.IsNameable ? From(asked with { IsCurrent = true }) : null;
    }

    /// <summary>The reviewer whose row the reader finds the ask of <paramref name="asked" /> in.</summary>
    public static Reviewer From(ReviewerReadout asked)
    {
        if (asked.Askee.PersonId is not { } personId)
            return asked.Askee.TeamId is { } teamId ? new Reviewer(ReviewerKind.UnroutedTeam, teamId, asked.Name) : new Reviewer(ReviewerKind.GitHub, null, null);

        if (!asked.IsCurrent)
            return new Reviewer(ReviewerKind.FormerMembers, null, null);

        return asked.IsNameable ? new Reviewer(ReviewerKind.Person, personId, asked.Name) : new Reviewer(ReviewerKind.Others, null, null);
    }
}
