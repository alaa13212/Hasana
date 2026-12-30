using Hasana.Application.Decisions;

namespace Hasana.Server.Client.Components;

/// <summary>What the person writes in answer to a Decision request, kept while the task stays open.</summary>
public sealed class TypedAnswer
{
    public DecideForm Form { get; } = new();

    /// <summary>The question it answers, as last asked of the person.</summary>
    public string Question { get; set; } = string.Empty;

    /// <summary>Whether it is on its way to the server.</summary>
    public bool IsSending { get; set; }

    /// <summary>Whether it holds words that were not sent.</summary>
    public bool HasWords => !IsSending && !string.IsNullOrWhiteSpace(Form.Answer);
}
