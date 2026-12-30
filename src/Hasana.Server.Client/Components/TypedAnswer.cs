using Hasana.Application.Decisions;

namespace Hasana.Server.Client.Components;

/// <summary>What the person writes in answer to a Decision request, kept while the task stays open.</summary>
/// <param name="onSent">Runs when it is no longer on its way, taken or refused.</param>
public sealed class TypedAnswer(Action onSent)
{
    private bool _isSending;

    public DecideForm Form { get; } = new();

    /// <summary>The question it answers, as last asked of the person.</summary>
    public string Question { get; set; } = string.Empty;

    /// <summary>Whether it holds words that were not sent.</summary>
    public bool HasWords => !_isSending && !string.IsNullOrWhiteSpace(Form.Answer);

    /// <summary>Runs <paramref name="send" />, which sends it to the server; its words go once that took them.</summary>
    public async Task SendAsync(Func<Task> send)
    {
        _isSending = true;
        try
        {
            await send();
            Form.Answer = string.Empty;
        }
        finally
        {
            _isSending = false;
            onSent();
        }
    }
}
