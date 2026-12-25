namespace Hasana.Domain.Forms;

/// <summary>Where a Form sends its tasks: the Intake of the team with <paramref name="TeamId" />, or of the team that owns its project when null, or to nobody.</summary>
public readonly record struct FormTarget(long? TeamId, bool IsNobody = false)
{
    public static readonly FormTarget OWN_INTAKE = default;
    public static readonly FormTarget NOBODY = new(null, IsNobody: true);

    /// <summary>Whether a Form open to anyone may send here: to the team that owns its project, or to nobody.</summary>
    public bool CanTakeFromAnyone => TeamId is null;
}
