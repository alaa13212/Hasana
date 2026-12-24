// ReSharper disable NotAccessedPositionalProperty.Global -- the script reads these, not this code.

using Hasana.Domain.Attachments;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Extensions;
using Hasana.Server.Client.Localisation;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Browser;

/// <summary>Where a file that is not ready stands, as an editor shows it: its words and the classes of its badge.</summary>
public sealed record FileState(string Words, string Class)
{
    public static FileState Of(ScanState scan, IStringLocalizer<Strings> localizer) => new(localizer.Name(scan), ScanBadge.ClassOf(scan));
}
