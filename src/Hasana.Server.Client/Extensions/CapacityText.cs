using System.Globalization;

namespace Hasana.Server.Client.Extensions;

public static class CapacityText
{
    /// <summary>A Weekly capacity as the reader writes numbers, to two decimals at most.</summary>
    public static string ToCapacityText(this decimal capacity) => capacity.ToString("0.##", CultureInfo.CurrentCulture);
}
