using System.Text.RegularExpressions;
using Hasana.Server.Client.Localisation;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Extensions;

/// <summary>Interface words with text a person typed set into them.</summary>
public static class UserTextExtensions
{
    private static readonly Regex PLACEHOLDER = new(@"\{([0-9]+)\}");

    /// <summary>
    ///     The words of <paramref name="key" /> with each text among <paramref name="arguments" /> shown as <see cref="UserText" /> where the words place it, and
    ///     any other argument, such as a date or a number, formatted for the culture, from <c>{0}</c> on.
    /// </summary>
    public static RenderFragment WithUserText(this IStringLocalizer<Strings> localizer, string key, params object[] arguments) => builder =>
    {
        string words = localizer[key, arguments.Select((argument, index) => argument is string ? $"{{{index}}}" : argument).ToArray()];
        string[] parts = PLACEHOLDER.Split(words);
        for (int index = 0; index < parts.Length; index++)
        {
            if (index % 2 == 0)
            {
                builder.AddContent(0, parts[index]);
                continue;
            }

            builder.OpenComponent<UserText>(1);
            builder.AddComponentParameter(2, nameof(UserText.Text), (string)arguments[int.Parse(parts[index])]);
            builder.CloseComponent();
        }
    };
}
