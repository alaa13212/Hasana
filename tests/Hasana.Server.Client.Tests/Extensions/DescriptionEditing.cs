using Bunit;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Tests.Extensions;

/// <summary>Opens the description of a Task pane for writing, as a person does with its pencil, and leaves a text as focus goes elsewhere.</summary>
internal static class DescriptionEditing
{
    /// <summary>Opens the description's editor once it may be typed in.</summary>
    public static Task EditDescriptionAsync<TComponent>(this IRenderedComponent<TComponent> rendered) where TComponent : IComponent =>
        rendered.WaitForElement("#edit-description:not([disabled])").ClickAsync();

    /// <summary>Has the person leave the text box with <paramref name="id" />, whose editor <paramref name="textArea" /> started.</summary>
    public static Task LeaveTextAsync<TComponent>(this IRenderedComponent<TComponent> rendered, StubBrowserTextArea textArea, string id) where TComponent : IComponent =>
        rendered.InvokeAsync(textArea.Started.Last(settings => settings.ToolbarId == $"{id}-toolbar").Left);
}
