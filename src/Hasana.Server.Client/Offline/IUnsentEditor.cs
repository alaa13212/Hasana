using Hasana.Application.RichText;

namespace Hasana.Server.Client.Offline;

/// <summary>An open editor of a text, which sends what is typed in it itself.</summary>
public interface IUnsentEditor
{
    /// <summary>Sends what waits.</summary>
    Task SaveAsync();

    /// <summary>Takes <paramref name="settled" />, which the person chose elsewhere on the page, in place of what waits; null to go back to the text as it was read.</summary>
    Task SettleOnAsync(SavedDescription? settled);
}
