namespace Hasana.Server.Client.Reading;

/// <summary>What the pages people open most read as they open.</summary>
public interface IPageReads
{
    /// <summary>Makes the reads that the page at <paramref name="address" /> opens with; nothing for a page it does not know.</summary>
    Task ReadAsync(OpenableAddress address);
}
