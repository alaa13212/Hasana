using Bunit;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Tests.Extensions;

/// <summary>Opens the description of a Task pane for writing, as a person does with its pencil.</summary>
internal static class DescriptionEditing
{
    /// <summary>Opens the description's editor once it may be typed in.</summary>
    public static void EditDescription<TComponent>(this IRenderedComponent<TComponent> rendered) where TComponent : IComponent =>
        rendered.WaitForElement("#edit-description:not([disabled])").Click();
}
