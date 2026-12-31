using Hasana.Application.Refusals;

namespace Hasana.Server.Client.Components;

/// <summary>What the words last searched for find; an answer to earlier words is dropped, and a refusal leaves nothing found.</summary>
internal sealed class LatestFinds<TItem>
{
    private long _version;

    public IReadOnlyList<TItem> Items { get; private set; } = [];

    /// <summary>Whether the answer to the last search is still awaited.</summary>
    public bool IsReading { get; private set; }

    /// <summary>What the last search was refused for; null when it was answered.</summary>
    public Refusal? Refusal { get; private set; }

    /// <summary>Takes what <paramref name="find" /> answers.</summary>
    public async Task SearchAsync(Func<Task<IReadOnlyList<TItem>>> find)
    {
        long version = ++_version;
        IsReading = true;
        try
        {
            IReadOnlyList<TItem> found = await find();
            if (version == _version)
                (Items, Refusal) = (found, null);
        }
        catch (RefusedException refused)
        {
            if (version == _version)
                (Items, Refusal) = ([], refused.Reason);
        }
        finally
        {
            if (version == _version)
                IsReading = false;
        }
    }
}
