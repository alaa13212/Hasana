using Hasana.Server.Client.Localisation;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Extensions;

/// <summary>The words for a project without a status.</summary>
internal static class ProjectStatusText
{
    /// <summary>The words for a project that has no status, since it was reopened when <paramref name="isSinceReopening" />, else as it never had one.</summary>
    public static LocalizedString NoProjectStatus(this IStringLocalizer<Strings> localizer, bool isSinceReopening) => localizer[isSinceReopening ? "NoStatusSinceReopening" : "NoStatusYet"];
}
