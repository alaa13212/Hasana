using Hasana.Application.Refusals;
using Hasana.Application.Validation;

namespace Hasana.Server.Client.Tests;

/// <summary>A one-answer form for testing <see cref="Forms.RefusalForm{TModel}" />.</summary>
public sealed class NameForm
{
    [ValidDisplayName(Refusal.MissingName)]
    public string Name { get; set; } = string.Empty;
}
