using System.Text.RegularExpressions;
using Hasana.Domain.Extensions;
using Hasana.Server.Client.Localisation;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Extensions;

/// <summary>Interface words with text a person typed set into them.</summary>
public static class UserTextExtensions
{
    private const string FIRST_PLACEHOLDER = "{0}";

    private static readonly Regex PLACEHOLDER = new(@"\{([0-9]+)\}");

    /// <summary>
    ///     The words of <paramref name="key" /> with each text among <paramref name="arguments" /> shown as <see cref="UserText" /> where the words place it, and
    ///     each <see cref="LeftToRightText" /> shown isolated left to right, each <see cref="LinkedText" /> shown as a link, and any other argument, such as a date or a number, formatted for the culture, from
    ///     <c>{0}</c> on.
    /// </summary>
    public static RenderFragment WithUserText(this IStringLocalizer<Strings> localizer, string key, params object[] arguments) => builder =>
    {
        string words = localizer[key, arguments.Select((argument, index) => argument is string or LeftToRightText or LinkedText ? $"{{{index}}}" : argument).ToArray()];
        string[] parts = PLACEHOLDER.Split(words);
        for (int index = 0; index < parts.Length; index++)
        {
            if (index % 2 == 0)
            {
                builder.AddContent(0, parts[index]);
                continue;
            }

            object argument = arguments[int.Parse(parts[index])];
            if (argument is LeftToRightText isolated)
            {
                builder.OpenElement(1, "bdi");
                builder.AddAttribute(2, "dir", "ltr");
                builder.AddContent(3, isolated.Text);
                builder.CloseElement();
                continue;
            }

            if (argument is LinkedText linked)
            {
                builder.OpenElement(6, "a");
                builder.AddAttribute(7, "class", "link");
                builder.AddAttribute(8, "href", linked.Href);
                builder.OpenComponent<UserText>(9);
                builder.AddComponentParameter(10, nameof(UserText.Text), linked.Text);
                builder.CloseComponent();
                builder.CloseElement();
                continue;
            }

            builder.OpenComponent<UserText>(4);
            builder.AddComponentParameter(5, nameof(UserText.Text), (string)argument);
            builder.CloseComponent();
        }
    };

    /// <summary>
    ///     The words of <paramref name="key" /> as plain text for an option of a list: the name they start with, the first of
    ///     <paramref name="arguments" />, as it is typed, any other text among them isolated.
    /// </summary>
    public static string OptionText(this IStringLocalizer<Strings> localizer, string key, params object[] arguments)
    {
        string words = localizer[key, arguments.Skip(1).Select(argument => argument is string text ? text.Isolated() : argument).Prepend(FIRST_PLACEHOLDER).ToArray()];
        int start = words.IndexOf(FIRST_PLACEHOLDER, StringComparison.Ordinal);
        return words.Remove(start, FIRST_PLACEHOLDER.Length).Insert(start, (string)arguments[0]);
    }

    /// <summary><paramref name="names" /> as one line of plain text, each isolated.</summary>
    public static string ListOf(this IStringLocalizer<Strings> localizer, IEnumerable<string> names) =>
        string.Join(localizer["ListSeparator"], names.Select(name => name.Isolated()));
}
