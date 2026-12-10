using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Browser;

/// <summary>An editable element, the HTML it starts with and the callback that hears each edit.</summary>
public readonly record struct EditorBinding(ElementReference Element, string Html, Func<string, Task> OnChanged);
