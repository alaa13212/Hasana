using Hasana.Application.Forms;
using Hasana.Application.Validation;

namespace Hasana.Server.Client.Forms;

/// <summary>A Form filled in to see how it is, with the name and email it asks people without an account for; null contact when it takes none of them.</summary>
internal sealed record PreviewFilling(FormFilling Answers, SenderContact? Contact) : ICompositeForm
{
    IEnumerable<object> ICompositeForm.Parts => Contact is null ? ((ICompositeForm)Answers).Parts : ((ICompositeForm)Answers).Parts.Prepend(Contact);
}
