namespace Hasana.RemoteService.Server;

/// <summary>A request feature that says the answer holds a result of at least <see cref="LEAST_BYTES" />.</summary>
internal sealed class LargeAnswer
{
    /// <summary>The size of the smallest result worth compressing.</summary>
    public const int LEAST_BYTES = 1024;

    public static readonly LargeAnswer INSTANCE = new();

    private LargeAnswer()
    {
    }
}
