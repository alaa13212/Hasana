using Hasana.Application.Reviews;

namespace Hasana.Server.Client.Components;

/// <summary>What the person types in a form about an Expected deliverable, kept while the task stays open.</summary>
/// <param name="item">The Expected deliverable as the form opened on it.</param>
/// <param name="read">Gives the words to keep when the form goes; empty for none.</param>
public sealed class ExpectedWords(ExpectedDeliverableView item, Func<string> read)
{
    /// <summary>The Expected deliverable as the form opened on it.</summary>
    public ExpectedDeliverableView Item { get; } = item;

    /// <summary>Whether they are on their way to the server.</summary>
    public bool IsSending { get; set; }

    /// <summary>The words to keep; empty for none.</summary>
    public string Text => IsSending ? string.Empty : read();
}
