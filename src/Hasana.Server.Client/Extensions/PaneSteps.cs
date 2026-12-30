using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Extensions;

/// <summary>How opening, changing and closing the pane beside a page moves through the browser's history.</summary>
public static class PaneSteps
{
    /// <summary>The state of a history entry that took the place of the one before it, as the page's script writes it too.</summary>
    private const string REPLACED = "replaced";

    /// <summary>What starts the state that <c>js/history.js</c> gives a step through the history, before the place it leads to.</summary>
    private const string STEP = "step:";

    /// <summary>Goes to <paramref name="address" />: as a step in the browser's history from a closed pane, else in place of what the pane showed before.</summary>
    public static void StepTo(this NavigationManager navigation, string address, bool isPaneOpen)
    {
        if (isPaneOpen)
            navigation.Replace(address);
        else
            navigation.NavigateTo(address);
    }

    /// <summary>Goes to <paramref name="address" /> in place of the address shown.</summary>
    public static void Replace(this NavigationManager navigation, string address) =>
        navigation.NavigateTo(address, new NavigationOptions { ReplaceHistoryEntry = true, HistoryEntryState = REPLACED });

    /// <summary>The value of <c>data-replaces-step</c> on a link that opens something in the pane; null for one that adds a step.</summary>
    public static string? MarkOf(bool isPaneOpen) => isPaneOpen ? "true" : null;

    /// <summary>Whether <paramref name="state" /> is of an entry that takes the place of the one shown.</summary>
    public static bool IsReplacing(string? state) => state == REPLACED;

    /// <summary>The place in the browser's history that a step with <paramref name="state" /> leads to; null when it is no such step.</summary>
    public static int? PlaceIn(string? state) =>
        state?.StartsWith(STEP, StringComparison.Ordinal) == true && int.TryParse(state.AsSpan(STEP.Length), out int place) ? place : null;
}
