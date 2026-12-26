using Bunit;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Tests.Extensions;

/// <summary>Narrows a list by its filter as a person does.</summary>
internal static class ListFilterExtensions
{
    extension<TPage>(IRenderedComponent<TPage> page) where TPage : IComponent
    {
        /// <summary>Opens a filter on the values of the field whose step has the id <paramref name="stepId" />, which starts with the filter's, and answers their words.</summary>
        public IReadOnlyList<string> OpenFilter(string stepId)
        {
            string id = stepId[..stepId.LastIndexOf('-')];
            if (page.Find($"#{id}-button").GetAttribute("aria-expanded") != "true")
                page.Find($"#{id}-button").Click();

            if (page.FindAll($"#{id}-menu .filter-step-head button") is [{ } back])
                back.Click();

            if (page.FindAll($"#{stepId}-values-options").Count == 0)
                page.Find($"#{id}-field{stepId[id.Length..]}").Click();

            return page.FindAll($"#{stepId}-values-options button").Select(option => option.TextContent.Trim()).ToList();
        }

        /// <summary>Picks or takes off the value with <paramref name="words" /> of the field whose step has the id <paramref name="stepId" />.</summary>
        public void PickFilter(string stepId, string words)
        {
            page.OpenFilter(stepId);
            page.FindAll($"#{stepId}-values-options button").Single(option => option.TextContent.Trim() == words).Click();
        }

        /// <summary>The words of the filters that narrow the list.</summary>
        public IReadOnlyList<string> FilterChips(string id) => page.FindAll($"#{id}-chips .filter-chip-open").Select(chip => string.Concat(chip.TextContent.Where(letter => letter is not ('\u2068' or '\u2069'))).Trim()).ToList();
    }
}
