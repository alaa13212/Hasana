namespace Hasana.Application.Forms;

/// <summary>What listing the Offered forms asks.</summary>
public sealed class OfferedFormsQuery
{
    /// <summary>The id of the team whose Offered forms are listed; null for those of every team.</summary>
    public long? TeamId { get; set; }
}
