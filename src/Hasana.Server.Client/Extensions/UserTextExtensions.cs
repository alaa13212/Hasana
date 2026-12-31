using System.Text.RegularExpressions;
using Hasana.Domain.Extensions;
using Hasana.Domain.Names;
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
    ///     each <see cref="LeftToRightText" /> shown isolated left to right, each <see cref="LinkedText" /> shown as a link, each <see cref="ListedText" /> shown as a <see cref="UserTextList" />, each <see cref="RenderFragment" /> shown as it is, and any other argument, such as a date or a number, formatted for the culture, from
    ///     <c>{0}</c> on.
    /// </summary>
    public static RenderFragment WithUserText(this IStringLocalizer<Strings> localizer, string key, params object[] arguments) => builder =>
    {
        string words = localizer[key, arguments.Select((argument, index) => argument is string or LeftToRightText or LinkedText or ListedText or RenderFragment ? $"{{{index}}}" : argument).ToArray()];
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
                builder.AddAttribute(9, "id", linked.Id);
                builder.AddAttribute(10, "onclick", linked.OnClick);
                builder.OpenComponent<UserText>(11);
                builder.AddComponentParameter(12, nameof(UserText.Text), linked.Text);
                builder.CloseComponent();
                builder.CloseElement();
                continue;
            }

            if (argument is ListedText listed)
            {
                builder.OpenComponent<UserTextList>(13);
                builder.AddComponentParameter(14, nameof(UserTextList.Texts), listed.Texts);
                builder.CloseComponent();
                continue;
            }

            if (argument is RenderFragment markup)
            {
                builder.AddContent(15, markup);
                continue;
            }

            builder.OpenComponent<UserText>(4);
            builder.AddComponentParameter(5, nameof(UserText.Text), (string)argument);
            builder.CloseComponent();
        }
    };

    /// <summary><paramref name="names" />, one or more, in one line of words, with a count of the others if there are any.</summary>
    public static RenderFragment NamesOf(this IStringLocalizer<Strings> localizer, NamesAndOthers names) => names switch
    {
        { Others: > 0 } => localizer.WithUserText("NamesAndOthers".PluralKey(names.Others), names.Names[0], names.Names[1], names.Others.ToString()),
        { Names: [{ } first, { } second, { } third] } => localizer.WithUserText("NamesThree", first, second, third),
        { Names: [{ } first, { } second] } => localizer.WithUserText("NamesTwo", first, second),
        _ => NameOf(names.Names[0]),
    };

    /// <summary>Each of <paramref name="names" />, one or more, in one line of words.</summary>
    public static RenderFragment EveryNameOf(this IStringLocalizer<Strings> localizer, IReadOnlyList<string> names) => names.Count <= NamesAndOthers.MOST_NAMED
        ? localizer.NamesOf(new NamesAndOthers(names, 0))
        : builder =>
        {
            builder.OpenComponent<UserTextList>(0);
            builder.AddComponentParameter(1, nameof(UserTextList.Texts), names);
            builder.CloseComponent();
        };

    /// <summary>
    ///     <paramref name="option" /> as plain text for an option of a list: its name as it is typed, and each text among <paramref name="others" />,
    ///     which fill <c>{1}</c> on, isolated.
    /// </summary>
    public static string OptionText(this IStringLocalizer<Strings> localizer, OptionWords option, params object[] others)
    {
        string words = localizer[option.Key, [FIRST_PLACEHOLDER, .. others.Select(other => other is string text ? text.Isolated() : other)]];
        int start = words.IndexOf(FIRST_PLACEHOLDER, StringComparison.Ordinal);
        return words.Remove(start, FIRST_PLACEHOLDER.Length).Insert(start, option.Name);
    }

    /// <summary><paramref name="names" /> as one line of plain text, each isolated.</summary>
    public static string ListOf(this IStringLocalizer<Strings> localizer, IEnumerable<string> names) =>
        string.Join(localizer["ListSeparator"], names.Select(name => name.Isolated()));

    /// <summary><paramref name="words" />, each words of the interface, as one line.</summary>
    public static LocalizedString ListOfWords(this IStringLocalizer<Strings> localizer, IEnumerable<string> words)
    {
        LocalizedString separator = localizer["ListSeparator"];
        return new LocalizedString(separator.Name, string.Join(separator, words));
    }

    private static RenderFragment NameOf(string name) => builder =>
    {
        builder.OpenComponent<UserText>(0);
        builder.AddComponentParameter(1, nameof(UserText.Text), name);
        builder.CloseComponent();
    };
}
