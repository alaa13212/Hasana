using System.Globalization;

namespace Hasana.Server.Client.Extensions;

public static class ClientDateExtensions
{
    private const string SHORT_DATE_FORMAT = "d";

    /// <summary>Formats <paramref name="date" /> as a short date in the current culture.</summary>
    public static string ToShortDate(this DateOnly date) => date.ToString(SHORT_DATE_FORMAT, CultureInfo.CurrentCulture);
}
