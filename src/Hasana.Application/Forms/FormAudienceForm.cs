using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Forms;

namespace Hasana.Application.Forms;

/// <summary>What opening or closing a Form asks.</summary>
public sealed class FormAudienceForm
{
    public long FormId { get; set; }

    [DefinedValue(Refusal.UnknownFormAudience)]
    public FormAudience Audience { get; set; }
}
