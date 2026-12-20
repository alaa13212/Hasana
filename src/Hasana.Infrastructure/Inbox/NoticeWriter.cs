using System.Globalization;
using System.Resources;
using Hasana.Domain.Inbox;
using Hasana.Domain.Localisation;

namespace Hasana.Infrastructure.Inbox;

internal sealed class NoticeWriter : INoticeWriter
{
    private const string DESCRIPTION_SUFFIX = "InDescription";
    private const string REFUSED_SUFFIX = "WithRefused";
    private const string PROJECT_SUFFIX = "OnProject";
    private const char ISOLATE_START = '\u2068';
    private const char ISOLATE_END = '\u2069';

    private static readonly ResourceManager STRINGS = new(typeof(NoticeStrings));

    public string Write(NoticeWording wording, Language language)
    {
        CultureInfo culture = language.CreateCulture();
        string key = wording.IsInDescription ? wording.Kind + DESCRIPTION_SUFFIX : wording.Kind.ToString();
        if (wording.RefusedItems is not null)
            key += REFUSED_SUFFIX;

        if (wording is { Kind: NoticeKind.FileInfected, Task: null })
            key += PROJECT_SUFFIX;

        string template = STRINGS.GetString(key, culture) ?? throw new InvalidOperationException($"NoticeStrings has no {key}.");
        return string.Format(culture, template, Isolate(wording.Actor), Isolate(wording.Task), Isolate(wording.Team), Isolate(wording.Client), Isolate(wording.File), wording.RefusedItems, wording.MappingRows, Isolate(wording.Project));
    }

    private static string Isolate(string? name) => name is null ? string.Empty : $"{ISOLATE_START}{name}{ISOLATE_END}";
}
