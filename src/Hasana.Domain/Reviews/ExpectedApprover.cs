using System.Text.Json.Serialization;

namespace Hasana.Domain.Reviews;

/// <summary>Who is to approve an Expected deliverable.</summary>
/// <param name="Id">The id of the person, team or Template role; null for the other kinds.</param>
public readonly record struct ExpectedApprover(ExpectedApproverKind Kind, long? Id = null)
{
    /// <summary>Whoever asks for the work of the task as it is handed over.</summary>
    public static readonly ExpectedApprover ASKER = new(ExpectedApproverKind.Asker);

    /// <summary>Somebody whom the person handing it over names.</summary>
    public static readonly ExpectedApprover SOMEBODY = new(ExpectedApproverKind.Somebody);

    /// <summary>The id of the person it names; null for none.</summary>
    [JsonIgnore]
    public long? PersonId => IdFor(ExpectedApproverKind.Person);

    /// <summary>The id of the team it names; null for none.</summary>
    [JsonIgnore]
    public long? TeamId => IdFor(ExpectedApproverKind.Team);

    /// <summary>The id of the Template role it names; null for none.</summary>
    [JsonIgnore]
    public long? RoleId => IdFor(ExpectedApproverKind.Role);

    /// <summary>The person with <paramref name="id" />.</summary>
    public static ExpectedApprover Person(long id) => new(ExpectedApproverKind.Person, id);

    /// <summary>The team with <paramref name="id" />.</summary>
    public static ExpectedApprover Team(long id) => new(ExpectedApproverKind.Team, id);

    /// <summary>Whoever fills the Template role with <paramref name="id" />.</summary>
    public static ExpectedApprover Role(long id) => new(ExpectedApproverKind.Role, id);

    private long? IdFor(ExpectedApproverKind kind) => Kind == kind ? Id : null;
}
