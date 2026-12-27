namespace Hasana.Server.Client.Reading;

/// <summary>What the parts of a page read once the page itself is known.</summary>
public interface IPageCardReads
{
    /// <summary>Makes the reads of the parts of the page at <paramref name="address" />; nothing for a page whose parts are not known.</summary>
    Task ReadAsync(OpenableAddress address);
}
