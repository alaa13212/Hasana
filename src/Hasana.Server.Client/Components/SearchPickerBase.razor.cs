using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Components;

/// <summary>Finds items by the words typed and lets the person pick one; each kind of item shows itself its own way.</summary>
public abstract partial class SearchPickerBase<TItem>
{
    /// <summary>What tells <paramref name="item" /> apart in its element id.</summary>
    protected abstract string KeyOf(TItem item);

    /// <summary>The name <paramref name="item" /> is shown by.</summary>
    protected abstract string NameOf(TItem item);

    /// <summary>The words shown after the name of <paramref name="item" />; null for none.</summary>
    protected abstract string? DetailOf(TItem item);

    /// <summary>The words shown when nothing matches <paramref name="text" />, which they quote.</summary>
    protected abstract RenderFragment NoMatch(string text);
}
