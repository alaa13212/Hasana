using Hasana.Domain.Calendar;
using Hasana.Domain.Forms;

namespace Hasana.Application.Forms;

/// <summary>A Public form as someone without an account fills it in, how it asks for their name and email, and the organisation's calendar its dates are picked in.</summary>
public sealed record PublicFormView(OpenFormView Form, ContactAsk NameAsk, ContactAsk EmailAsk, CalendarSettings Calendar)
{
    /// <summary>The Public form of <paramref name="readout" />, read with its questions.</summary>
    public static PublicFormView From(PublicFormReadout readout) =>
        new(OpenFormView.From(readout.Form, readout.IntroductionHtml), readout.Form.NameAsk, readout.Form.EmailAsk, readout.Calendar);
}
