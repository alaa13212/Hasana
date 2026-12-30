using Hasana.Application.Projects;
using Hasana.Server.Client.Localisation;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Extensions;

/// <summary>The words for a project without a status.</summary>
internal static class ProjectStatusText
{
    /// <summary>The words for a project that has no status, as <paramref name="gap" /> says why, null for one that never had any.</summary>
    public static string NoProjectStatus(this IStringLocalizer<Strings> localizer, StatusGap? gap) => gap is { } why ? localizer.Name(why) : localizer["NoStatusYet"];
}
