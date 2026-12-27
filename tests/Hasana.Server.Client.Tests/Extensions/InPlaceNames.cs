using Bunit;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Tests.Extensions;

/// <summary>Types names where they show, as a person does.</summary>
internal static class InPlaceNames
{
    /// <summary>Types <paramref name="name" /> in the box <paramref name="id" /> and presses Enter.</summary>
    public static void EnterName<TComponent>(this IRenderedComponent<TComponent> rendered, string id, string name) where TComponent : IComponent
    {
        rendered.Find($"#{id}").Input(name);
        rendered.Find($"#{id}").KeyDown("Enter");
    }

    /// <summary>Presses the name <paramref name="id" /> and gives it a new one.</summary>
    public static void Rename<TComponent>(this IRenderedComponent<TComponent> rendered, string id, string name) where TComponent : IComponent
    {
        rendered.Find($"#{id}").Click();
        rendered.EnterName($"{id}-name", name);
    }
}
