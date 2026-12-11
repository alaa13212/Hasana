using System.Text.RegularExpressions;
using Hasana.Server.Client.Localisation;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Extensions;

/// <summary>Interface words with text a person typed set into them.</summary>
public static class UserTextExtensions
{
    private static readonly Regex PLACEHOLDER = new(@"\{([0-9]+)\}");

    /// <summary>The words of <paramref name="key" /> with each of <paramref name="userTexts" /> shown as <see cref="UserText" /> where the words place it, from <c>{0}</c> on.</summary>
    public static RenderFragment WithUserText(this IStringLocalizer<Strings> localizer, string key, params string[] userTexts) => builder =>
    {
        string words = localizer[key, userTexts.Select((_, index) => $"{{{index}}}").ToArray<object>()];
        string[] parts = PLACEHOLDER.Split(words);
        for (int index = 0; index < parts.Length; index++)
        {
            if (index % 2 == 0)
            {
                builder.AddContent(0, parts[index]);
                continue;
            }

            builder.OpenComponent<UserText>(1);
            builder.AddComponentParameter(2, nameof(UserText.Text), userTexts[int.Parse(parts[index])]);
            builder.CloseComponent();
        }
    };
}
