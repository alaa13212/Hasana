using System.Globalization;
using System.Resources;
using Hasana.Domain.DailyChecks;
using Hasana.Domain.Localisation;
using Hasana.Infrastructure.Slack;

namespace Hasana.Infrastructure.DailyChecks;

/// <summary>Writes the report of a Daily check in one language, with a line above it on those with one of the reasons to mention people.</summary>
internal sealed class DailyCheckReport(Language language, MentionReason reasons)
{
    private const string TITLE_KEY = "Title";
    private const string MENTIONS_KEY = "Mentions";
    private const string PRAISE_KEY = "Praise";
    private const string YES = "✅";
    private const string NO = "❌";
    private const string UNKNOWN = "–";

    private static readonly ResourceManager STRINGS = new(typeof(DailyCheckStrings));

    /// <summary>The keys of the names of the columns, in order.</summary>
    private static readonly string[] COLUMN_KEYS = ["Name", "Total", "Overdue", "FutureDue", "DailyUpdate"];

    /// <summary>The reasons to mention people, in the order of the praise for having none of them.</summary>
    private static readonly MentionReason[] REASONS = [MentionReason.NoDailyUpdate, MentionReason.NoFutureDue, MentionReason.Overdue];

    private readonly CultureInfo _culture = language.CreateCulture();

    /// <summary>What notifications say of the report.</summary>
    public string Title => WordsOf(TITLE_KEY);

    private IReadOnlyList<string> Heading => COLUMN_KEYS.Select(WordsOf).ToList();

    /// <summary>The report on <paramref name="members" /> in the order of their names, in as many parts as Slack needs messages for it; without those whose accounts are <paramref name="reported" />, and without the opening once any is.</summary>
    public IReadOnlyList<DailyCheckReportPart> Write(IReadOnlyList<ReportedMember> members, IReadOnlyCollection<string> reported)
    {
        IReadOnlyList<string> opening = reported.Count == 0 ? OpeningOn(members) : [];
        IReadOnlyList<string> heading = Heading;
        int headingLength = LengthOf(heading);
        List<DailyCheckReportPart> parts = [];
        List<string> accountIds = [];
        List<IReadOnlyList<string>> rows = [heading];
        int length = headingLength;
        foreach (ReportedMember member in members.Where(member => !reported.Contains(member.AccountId)).OrderBy(member => member.Name, StringComparer.Create(_culture, ignoreCase: true)).ThenBy(member => member.AccountId, StringComparer.Ordinal))
        {
            IReadOnlyList<string> row = RowOf(member);
            if (rows.Count == SlackTable.MAX_ROWS || length + LengthOf(row) > SlackTable.MAX_CHARACTERS)
            {
                parts.Add(new DailyCheckReportPart(opening, new SlackTable(rows), accountIds));
                (opening, accountIds, rows, length) = ([], [], [heading], headingLength);
            }

            accountIds.Add(member.AccountId);
            rows.Add(row);
            length += LengthOf(row);
        }

        if (accountIds.Count > 0)
            parts.Add(new DailyCheckReportPart(opening, new SlackTable(rows), accountIds));

        return parts;
    }

    private static int LengthOf(IReadOnlyList<string> row) => row.Sum(cell => cell.Length);

    private static string MarkOf(bool isSo) => isSo ? YES : NO;

    /// <summary>The line that mentions those of <paramref name="members" /> with a reason, in as many paragraphs as Slack needs for it, or praises them all when none has one; empty without a reason to look for.</summary>
    private IReadOnlyList<string> OpeningOn(IReadOnlyList<ReportedMember> members)
    {
        if (reasons == MentionReason.None)
            return [];

        string[] mentions = members.Where(member => (member.Reasons & reasons) != MentionReason.None).Select(member => $"<@{member.AccountId}>").ToArray();
        if (mentions.Length == 0)
            return [string.Join(' ', REASONS.Where(reason => reasons.HasFlag(reason)).Select(reason => WordsOf(PRAISE_KEY + reason)).Prepend(WordsOf(PRAISE_KEY)))];

        List<string> paragraphs = [WordsOf(MENTIONS_KEY)];
        foreach (string mention in mentions)
        {
            if (paragraphs[^1].Length + 1 + mention.Length > SlackPost.MAX_PARAGRAPH_LENGTH)
                paragraphs.Add(mention);
            else
                paragraphs[^1] += $" {mention}";
        }

        return paragraphs;
    }

    private IReadOnlyList<string> RowOf(ReportedMember member) => member.Figures is { } figures
        ? [member.Name, figures.Total.ToString(_culture), figures.Overdue.ToString(_culture), MarkOf(figures.HasFutureDue), MarkOf(member.HasPosted)]
        : [member.Name, UNKNOWN, UNKNOWN, UNKNOWN, MarkOf(member.HasPosted)];

    private string WordsOf(string key) => STRINGS.GetString(key, _culture) ?? throw new InvalidOperationException($"DailyCheckStrings has no {key}.");
}
