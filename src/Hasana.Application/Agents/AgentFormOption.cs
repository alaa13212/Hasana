// ReSharper disable NotAccessedPositionalProperty.Global -- an agent reads these answer fields, not this code.

using Hasana.Application.Forms;

namespace Hasana.Application.Agents;

/// <summary>An option an answer picks by its id, shown by its words.</summary>
public sealed record AgentFormOption(long Id, string Name)
{
    /// <summary><paramref name="option" /> as an agent reads it.</summary>
    public static AgentFormOption From(FormOptionView option) => new(option.Id, option.IsYes is { } isYes ? isYes ? "Yes" : "No" : option.Name);
}
