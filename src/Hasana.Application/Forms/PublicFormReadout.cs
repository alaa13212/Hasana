using Hasana.Domain.Calendar;
using Hasana.Domain.Forms;

namespace Hasana.Application.Forms;

/// <summary>What a <see cref="PublicFormView" /> is made of: the Form, the HTML above its questions, and the organisation's calendar.</summary>
public readonly record struct PublicFormReadout(Form Form, string IntroductionHtml, CalendarSettings Calendar)
{
    /// <summary>The most bytes a file may be; null while only links are taken.</summary>
    public long? FileSizeLimit { get; init; }

    /// <summary>The site key of the organisation's keys to Cloudflare Turnstile; null without keys.</summary>
    public string? TurnstileSiteKey { get; init; }
}
