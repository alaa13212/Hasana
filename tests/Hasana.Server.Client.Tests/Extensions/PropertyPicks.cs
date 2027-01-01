using Bunit;
using Hasana.Server.Client.Components;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Tests.Extensions;

/// <summary>Reads and picks the options of a property picker by its button's element id, as a person does by opening it.</summary>
internal static class PropertyPicks
{
    /// <summary>The words of each option of the picker <paramref name="id" />, in order; the picker is left closed.</summary>
    public static IReadOnlyList<string> OptionsOf<TComponent>(this IRenderedComponent<TComponent> rendered, string id) where TComponent : IComponent
    {
        rendered.Find($"#{id}").Click();
        List<string> words = rendered.FindAll($"#{id}-options .picker-option > .truncate").Select(option => option.TextContent.Trim()).ToList();
        rendered.Find($"#{id}").Click();
        return words;
    }

    /// <summary>The words of what the picker <paramref name="id" /> has picked.</summary>
    public static string PickedIn<TComponent>(this IRenderedComponent<TComponent> rendered, string id) where TComponent : IComponent => rendered.Find($"#{id} .property-words").TextContent.Trim();

    /// <summary>The label above the picker <paramref name="id" />.</summary>
    public static string LabelOf<TComponent>(this IRenderedComponent<TComponent> rendered, string id) where TComponent : IComponent => rendered.Find($"div:has(> div > #{id}) > .label").TextContent.Trim();

    /// <summary>Opens the picker <paramref name="id" /> and picks its option at <paramref name="index" />.</summary>
    public static void Pick<TComponent>(this IRenderedComponent<TComponent> rendered, string id, int index) where TComponent : IComponent
    {
        rendered.Find($"#{id}").Click();
        rendered.Find($"#{id}-option-{index}").Click();
    }

    /// <summary>Opens the picker <paramref name="id" /> and searches it for <paramref name="words" />.</summary>
    public static void SearchFor<TComponent>(this IRenderedComponent<TComponent> rendered, string id, string words) where TComponent : IComponent
    {
        rendered.Find($"#{id}").Click();
        rendered.Find($"#{id}-search").Input(words);
    }
    /// <summary>Has the date picker <paramref name="id" /> pick <paramref name="date" />.</summary>
    public static Task PickDateAsync<TComponent>(this IRenderedComponent<TComponent> rendered, string id, DateOnly date) where TComponent : class, IComponent
    {
        IRenderedComponent<DatePicker> picker = rendered.FindComponents<DatePicker>().Single(shown => shown.Instance.Id == id);
        return picker.InvokeAsync(() => picker.Instance.ValueChanged.InvokeAsync(date));
    }
}
