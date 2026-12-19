using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Forms;

/// <summary>What an <c>OptionField</c> hands the control it is given in place of its select.</summary>
public sealed record OptionControl<TValue>(string Id, string Label, IReadOnlyList<TValue> Items, Func<TValue, string> ItemText, TValue? Value, EventCallback<TValue> ValueChanged);
