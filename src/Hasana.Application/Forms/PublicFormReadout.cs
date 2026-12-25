using Hasana.Domain.Calendar;
using Hasana.Domain.Forms;

namespace Hasana.Application.Forms;

/// <summary>What a <see cref="PublicFormView" /> is made of: the Form, the HTML above its questions, and the organisation's calendar.</summary>
public readonly record struct PublicFormReadout(Form Form, string IntroductionHtml, CalendarSettings Calendar);
