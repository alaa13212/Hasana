namespace Hasana.Domain.Forms;

/// <summary>How a Public form asks someone without an account for their name, or for their email; stored as its number.</summary>
public enum ContactAsk
{
    /// <summary>They must answer.</summary>
    Required,

    /// <summary>They may leave it empty.</summary>
    Optional,

    /// <summary>They are not asked.</summary>
    NotAsked,
}
