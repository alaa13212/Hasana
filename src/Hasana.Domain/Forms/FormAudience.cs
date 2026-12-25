namespace Hasana.Domain.Forms;

/// <summary>Who may send a Form; stored as its number.</summary>
public enum FormAudience
{
    /// <summary>Nobody: the Form is closed.</summary>
    Nobody,

    /// <summary>Everyone signed in.</summary>
    Organisation,

    /// <summary>Anyone who has the link, with or without an account: the Form is a Public form while the organisation allows those.</summary>
    Anyone,
}
