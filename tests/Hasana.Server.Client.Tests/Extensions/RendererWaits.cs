using AngleSharp.Dom;
using Bunit;
using Microsoft.AspNetCore.Components;

// ReSharper disable once CheckNamespace -- the tests' own namespace is searched before the usings, so these win over bUnit's waits.
namespace Hasana.Server.Client.Tests;

/// <summary>
///     bUnit's waits, which every test here uses in their place: they also wait until the renderer has finished what it was doing.
///     bUnit's own return while the renderer is still at work, and an event sent then is queued and not yet handled when the next line runs.
/// </summary>
internal static class RendererWaits
{
    public static void WaitForAssertion<TComponent>(this IRenderedComponent<TComponent> rendered, Action assertion, TimeSpan? timeout = null) where TComponent : IComponent
    {
        RenderedComponentWaitForHelperExtensions.WaitForAssertion(rendered, assertion, timeout);
        rendered.FinishRendererWork();
    }

    public static void WaitForState<TComponent>(this IRenderedComponent<TComponent> rendered, Func<bool> isReached, TimeSpan? timeout = null) where TComponent : IComponent
    {
        RenderedComponentWaitForHelperExtensions.WaitForState(rendered, isReached, timeout);
        rendered.FinishRendererWork();
    }

    public static IElement WaitForElement<TComponent>(this IRenderedComponent<TComponent> rendered, string selector) where TComponent : IComponent
    {
        IElement element = RenderedComponentWaitForHelperExtensions.WaitForElement(rendered, selector);
        rendered.FinishRendererWork();
        return element;
    }

    /// <summary>The renderer does one thing at a time, so this runs once it is done with what came before.</summary>
    private static void FinishRendererWork<TComponent>(this IRenderedComponent<TComponent> rendered) where TComponent : IComponent =>
        rendered.InvokeAsync(() => { }).GetAwaiter().GetResult();
}
