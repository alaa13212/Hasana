namespace Hasana.Infrastructure.Highlighting;

/// <summary>The places one person may hold at once, and how much of their work holds or waits for one.</summary>
internal sealed class TextShare(int places) : IDisposable
{
    public SemaphoreSlim Places { get; } = new(places);

    public int Count { get; set; }

    public void Dispose() => Places.Dispose();
}
