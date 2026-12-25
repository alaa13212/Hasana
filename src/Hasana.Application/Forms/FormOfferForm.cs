namespace Hasana.Application.Forms;

/// <summary>What offering a Form, or taking it off the Offered forms, asks.</summary>
public sealed class FormOfferForm
{
    public long FormId { get; set; }

    public bool IsOffered { get; set; }
}
