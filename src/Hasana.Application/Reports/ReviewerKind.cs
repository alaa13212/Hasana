namespace Hasana.Application.Reports;

/// <summary>Whose reviews a row of a Report's reviewer table tells of, in the order the rows that are no person stand in.</summary>
public enum ReviewerKind
{
    /// <summary>One person, by name.</summary>
    Person,

    /// <summary>Everyone the reader may not see by name.</summary>
    Others,

    /// <summary>A team, for reviews it had not routed.</summary>
    UnroutedTeam,

    /// <summary>GitHub, for Pull requests.</summary>
    GitHub,

    /// <summary>Former members.</summary>
    FormerMembers,
}
