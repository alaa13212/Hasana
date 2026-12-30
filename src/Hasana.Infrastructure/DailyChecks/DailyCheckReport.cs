using System.Globalization;
using System.Resources;
using Hasana.Domain.Localisation;
using Hasana.Infrastructure.Slack;

namespace Hasana.Infrastructure.DailyChecks;

/// <summary>Writes the report of a Daily check in one language.</summary>
internal sealed class DailyCheckReport(Language language)
{
    private const string TITLE_KEY = "Title";
    private const string YES = "✅";
    private const string NO = "❌";
    private const string UNKNOWN = "–";

    private static readonly ResourceManager STRINGS = new(typeof(DailyCheckStrings));

    /// <summary>The keys of the names of the columns, in order.</summary>
    private static readonly string[] COLUMN_KEYS = ["Name", "Total", "Overdue", "FutureDue"];

    private readonly CultureInfo _culture = language.CreateCulture();

    /// <summary>What notifications say of the report.</summary>
    public string Title => WordsOf(TITLE_KEY);

    private IReadOnlyList<string> Heading => COLUMN_KEYS.Select(WordsOf).ToList();

    /// <summary>The report on <paramref name="members" /> in the order of their names, in as many parts as Slack needs messages for it.</summary>
    public IReadOnlyList<DailyCheckReportPart> Write(IEnumerable<ReportedMember> members)
    {
        IReadOnlyList<string> heading = Heading;
        int headingLength = LengthOf(heading);
        List<DailyCheckReportPart> parts = [];
        List<string> accountIds = [];
        List<IReadOnlyList<string>> rows = [heading];
        int length = headingLength;
        foreach (ReportedMember member in members.OrderBy(member => member.Name, StringComparer.Create(_culture, ignoreCase: true)).ThenBy(member => member.AccountId, StringComparer.Ordinal))
        {
            IReadOnlyList<string> row = RowOf(member);
            if (rows.Count == SlackTable.MAX_ROWS || length + LengthOf(row) > SlackTable.MAX_CHARACTERS)
            {
                parts.Add(new DailyCheckReportPart(accountIds, new SlackTable(rows)));
                (accountIds, rows, length) = ([], [heading], headingLength);
            }

            accountIds.Add(member.AccountId);
            rows.Add(row);
            length += LengthOf(row);
        }

        if (accountIds.Count > 0)
            parts.Add(new DailyCheckReportPart(accountIds, new SlackTable(rows)));

        return parts;
    }

    private static int LengthOf(IReadOnlyList<string> row) => row.Sum(cell => cell.Length);

    private IReadOnlyList<string> RowOf(ReportedMember member) => member.Figures is { } figures
        ? [member.Name, figures.Total.ToString(_culture), figures.Overdue.ToString(_culture), figures.HasFutureDue ? YES : NO]
        : [member.Name, UNKNOWN, UNKNOWN, UNKNOWN];

    private string WordsOf(string key) => STRINGS.GetString(key, _culture) ?? throw new InvalidOperationException($"DailyCheckStrings has no {key}.");
}
