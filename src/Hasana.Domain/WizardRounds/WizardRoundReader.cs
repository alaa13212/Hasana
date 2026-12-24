using System.Text.Json;
using System.Text.RegularExpressions;
using Hasana.Domain.Extensions;

namespace Hasana.Domain.WizardRounds;

/// <summary>Reads a round from <paramref name="root" />, ending at the first thing wrong with it.</summary>
internal sealed class WizardRoundReader(JsonElement root)
{
    private const int MAX_CARDS = 3;
    private const int USUAL_STEP = 1;

    private static readonly Regex VERSION = new(@"^\d{1,9}(\.\d{1,9}){1,2}$", RegexOptions.CultureInvariant);

    private readonly HashSet<string> _ids = new();

    public WizardRound Read()
    {
        JsonElement config = root.PartOf("config") ?? throw Not(WizardProblemKind.MissingTitle);
        string title = config.FilledWordsOf("title") ?? throw Not(WizardProblemKind.MissingTitle);
        if (config.WordsOf("needs_wizard") is { } version && !VERSION.IsMatch(version))
            throw Not(WizardProblemKind.WrongVersion);

        IReadOnlyList<JsonElement> questions = root.ListOf("questions");
        return questions.Count == 0
            ? throw Not(WizardProblemKind.NoQuestions)
            : new WizardRound(title, config.FilledWordsOf("tagline"), questions.Select((question, index) => ReadNumbered(question, index + 1)).ToList());
    }

    /// <summary>Reads the question that is <paramref name="number" />th in the round, which whatever is wrong with it is told of.</summary>
    private WizardQuestion ReadNumbered(JsonElement record, int number)
    {
        try
        {
            string section = RequireWords(record, "section");
            return ReadQuestion(record, section) with { FollowUps = record.ListOf("followups").Select(followUp => ReadFollowUp(followUp, record)).ToList() };
        }
        catch (WizardFileException wrong)
        {
            throw new WizardFileException(wrong.Problem with { QuestionNumber = number });
        }
    }

    private WizardQuestion ReadFollowUp(JsonElement record, JsonElement above)
    {
        List<string> when = record.ListOf("when").Select(WizardJsonExtensions.ReadWords).ToList();
        HashSet<string> offered = ReadOptions(above).Select(option => option.Label).ToHashSet();
        if (above.PartOf("type") is not null || record.PartOf("type") is not null || record.ListOf("followups").Count > 0 || !when.All(offered.Contains))
            throw Not(WizardProblemKind.WrongFollowUp);

        return ReadQuestion(record, RequireWords(above, "section")) with { When = when };
    }

    private WizardQuestion ReadQuestion(JsonElement record, string section)
    {
        if (record.ValueKind != JsonValueKind.Object)
            throw WizardJsonExtensions.Wrong();

        WizardQuestionKind kind = KindOf(record);
        if (IsFilled(record.PartOf("detail")))
            throw Not(WizardProblemKind.Evidence);

        if (IsFilled(record.PartOf("extra")))
            throw Not(WizardProblemKind.Popup);

        bool isTypingAllowed = kind != WizardQuestionKind.Table && record.FlagOf("custom", true);
        IReadOnlyList<WizardOption> options = kind == WizardQuestionKind.Number ? [] : ReadOptions(record);
        if (kind != WizardQuestionKind.Number && options.Count == 0 && (!isTypingAllowed || record.PartOf("options") is null))
            throw Not(WizardProblemKind.MissingOptions);

        return new WizardQuestion(RequireId(record, _ids), section, RequireWords(record, "title"), kind)
        {
            Question = record.FilledWordsOf("question"),
            Context = record.FilledWordsOf("context"),
            Options = options,
            IsTypingAllowed = isTypingAllowed,
            TypedLabel = record.FilledWordsOf("customLabel"),
            IsSkippable = record.FlagOf("skip", true),
            Recommended = kind == WizardQuestionKind.Number ? record.NumberOf("recommend")?.ToInvariantString() : record.FilledWordsOf("recommend"),
            Because = record.FilledWordsOf("because"),
            Range = kind == WizardQuestionKind.Number ? ReadRange(record) : null,
            Lines = kind == WizardQuestionKind.Table ? ReadLines(record) : [],
            Links = record.ListOf("links").Select(ReadLink).ToList(),
        };
    }

    private static WizardQuestionKind KindOf(JsonElement record) => record.WordsOf("type") switch
    {
        null => WizardQuestionKind.Choice,
        WizardFormat.TYPE_TABLE => WizardQuestionKind.Table,
        WizardFormat.TYPE_NUMBER => WizardQuestionKind.Number,
        WizardFormat.TYPE_RANKING => throw Not(WizardProblemKind.Ranking),
        WizardFormat.TYPE_BRACKET => throw Not(WizardProblemKind.Bracket),
        _ => throw Not(WizardProblemKind.UnknownType),
    };

    private static List<WizardOption> ReadOptions(JsonElement record)
    {
        IReadOnlyList<JsonElement> options = record.ListOf("options");
        if (options.Count(option => option.ValueKind == JsonValueKind.Object) > MAX_CARDS)
            throw Not(WizardProblemKind.TooManyCards);

        List<WizardOption> read = options.Select(ReadOption).ToList();
        return read.DistinctBy(option => option.Label).Count() == read.Count ? read : throw Not(WizardProblemKind.RepeatedOption);
    }

    private static WizardOption ReadOption(JsonElement option)
    {
        WizardOption read = option.ValueKind == JsonValueKind.Object
            ? new WizardOption(option.FilledWordsOf("label") ?? string.Empty, option.FilledWordsOf("text"))
            : new WizardOption(option.ReadWords(), null);
        return string.IsNullOrWhiteSpace(read.Label) ? throw Not(WizardProblemKind.MissingOptions) : read;
    }

    private static WizardRange ReadRange(JsonElement record)
    {
        decimal? step = record.PartOf("step") is null ? USUAL_STEP : record.NumberOf("step");
        return (record.NumberOf("min"), record.NumberOf("max"), step) is ({ } min, { } max, { } apart and > 0) && min < max && WizardRange.CanCount(min, max)
            ? new WizardRange(min, max, apart, record.FilledWordsOf("unit"))
            : throw Not(WizardProblemKind.WrongRange);
    }

    private static List<WizardLine> ReadLines(JsonElement record)
    {
        IReadOnlyList<JsonElement> rows = record.ListOf("items");
        if (rows.Count == 0 || record.ListOf("options").Any(option => option.ValueKind == JsonValueKind.Object))
            throw Not(WizardProblemKind.WrongRows);

        HashSet<string> ids = new();
        return rows.Select(row => new WizardLine(RequireId(row, ids), RequireWords(row, "label"))
        {
            Note = row.FilledWordsOf("note"),
            Recommended = row.FilledWordsOf("recommend"),
            Because = row.FilledWordsOf("because"),
        }).ToList();
    }

    private static WizardLink ReadLink(JsonElement link)
    {
        string address = link.FilledWordsOf("url") ?? throw WizardJsonExtensions.Wrong();
        return new WizardLink(link.FilledWordsOf("label") ?? address, address.IsWebAddress() ? address.Trim() : null);
    }

    private static bool IsFilled(JsonElement? part) => part is { } filled && !(filled.ValueKind == JsonValueKind.Array && filled.GetArrayLength() == 0);

    private static string RequireId(JsonElement record, HashSet<string> taken)
    {
        string id = RequireWords(record, "id");
        if (id.Length > WizardAnswer.MAX_ID_LENGTH)
            throw Not(WizardProblemKind.MissingWords);

        return taken.Add(id) ? id : throw Not(WizardProblemKind.RepeatedId);
    }

    private static string RequireWords(JsonElement record, string name)
    {
        if (record.ValueKind != JsonValueKind.Object)
            throw WizardJsonExtensions.Wrong();

        return record.FilledWordsOf(name) ?? throw Not(WizardProblemKind.MissingWords);
    }

    private static WizardFileException Not(WizardProblemKind kind) => new(new WizardProblem(kind));
}
