namespace Hasana.Domain.Forms;

/// <summary>Where a Form sends its tasks: the Intake of the team with <paramref name="TeamId" />, or of the team that owns its project when null, or to nobody.</summary>
public readonly record struct FormTarget(long? TeamId, bool IsNobody = false)
{
    public static readonly FormTarget OWN_INTAKE = default;
    public static readonly FormTarget NOBODY = new(null, IsNobody: true);

    /// <summary>The id of the Template role whose filler's Intake a Form of a project template sends to; null for none and in a project.</summary>
    public long? RoleId { get; init; }

    /// <summary>The id of the deleted team the Form sent to before nobody, until a target is chosen again; null for none.</summary>
    public long? DeletedTeamId { get; init; }

    /// <summary>Whether a Form open to anyone may send here: to the team that owns its project, or to nobody.</summary>
    public bool CanTakeFromAnyone => TeamId is null;

    /// <summary>Whether the team that owns the project may offer a Form that sends here: to its own Intake, or, in a project template, to a Template role it may fill itself.</summary>
    public bool CanBeOffered => !IsNobody && TeamId is null;

    /// <summary>To whoever fills the Template role with <paramref name="roleId" />.</summary>
    public static FormTarget Role(long roleId) => new(null) { RoleId = roleId };

    /// <summary>To nobody, in place of the deleted team with <paramref name="teamId" />.</summary>
    public static FormTarget InPlaceOf(long teamId) => NOBODY with { DeletedTeamId = teamId };

    /// <summary>This target as it may replace <paramref name="before" />, which alone tells of a deleted team.</summary>
    public FormTarget After(FormTarget before) => this == before ? this : this with { DeletedTeamId = null };
}
