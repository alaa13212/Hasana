using Hasana.Application.Refusals;
using Hasana.Application.Validation;

namespace Hasana.Application.Import;

/// <summary>A pasted Asana token.</summary>
public sealed class AsanaTokenForm
{
    /// <summary>The longest token taken.</summary>
    public const int MAX_LENGTH = 500;

    [RequiredText(Refusal.MissingAsanaToken, MAX_LENGTH)]
    public string Token { get; set; } = string.Empty;
}
