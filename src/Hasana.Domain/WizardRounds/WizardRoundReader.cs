using System.Text.Json;
using System.Text.RegularExpressions;
using Hasana.Domain.Extensions;

namespace Hasana.Domain.WizardRounds;

/// <summary>Reads a round from <paramref name="root" />, ending at the first thing wrong with it.</summary>
internal sealed class WizardRoundReader(JsonElement root)
{
    private const int MAX_CARDS = 3;
    private const int USUAL_STEP = 1;
    private const int MIN_RANKING = 2;
    private const int MAX_RANKING = 10;
    private const int MIN_BRACKET = 4;

    private static readonly Regex VERSION = new(@"^\d{1,9}(\.\d{1,9}){1,2}$", RegexOptions.CultureInvariant);

    private readonly HashSet<string> _ids = new();

    public WizardRound Read()
    {
        string title = ReadTitle();
        CheckVersion();
        return new WizardRound(title, ReadTagline(), ListQuestions().Select((question, index) => ReadNumbered(question, index + 1)).ToList());
    }

    /// <summary>What is wrong with the round as a whole, then the first thing wrong with each of its questions; none for a round that reads.</summary>
    public IReadOnlyList<WizardProblem> FindProblems()
    {
        IReadOnlyList<JsonElement> questions = [];
        List<WizardProblem?> found = [ProblemOf(() => ReadTitle()), ProblemOf(CheckVersion), ProblemOf(() => ReadTagline()), ProblemOf(() => questions = ListQuestions())];
        found.AddRange(questions.Select((question, index) => ProblemOf(() => ReadNumbered(question, index + 1))));
        return found.OfType<WizardProblem>().ToList();
    }

    /// <summary>What ends <paramref name="read" />; null when nothing does.</summary>
    private static WizardProblem? ProblemOf(Action read)
    {
        try
        {
            read();
            return null;
        }
        catch (WizardFileException wrong)
        {
            return wrong.Problem;
        }
    }

    private string ReadTitle() => root.PartOf("config")?.FilledWordsOf("title") ?? throw Not(WizardProblemKind.MissingTitle);

    private string? ReadTagline() => root.PartOf("config")?.FilledWordsOf("tagline");

    private void CheckVersion()
    {
        if (root.PartOf("config")?.WordsOf("needs_wizard") is { } version && !VERSION.IsMatch(version))
            throw Not(WizardProblemKind.WrongVersion);
    }

    private IReadOnlyList<JsonElement> ListQuestions() => root.ListOf("questions") is [_, ..] questions ? questions : throw Not(WizardProblemKind.NoQuestions);

    /// <summary>Reads the question that is <paramref name="number" />th in the round, which whatever is wrong with it is told of.</summary>
    private WizardQuestion ReadNumbered(JsonElement record, int number)
    {
        try
        {
            string section = RequireWords(record, "section");
            WizardQuestion question = ReadQuestion(record, section);
            return question with { FollowUps = ReadFollowUps(record, question) };
        }
        catch (WizardFileException wrong)
        {
            throw new WizardFileException(wrong.Problem with { QuestionNumber = number });
        }
    }

    /// <summary>Reads the follow-ups of <paramref name="above" />, which <paramref name="record" /> holds.</summary>
    private List<WizardQuestion> ReadFollowUps(JsonElement record, WizardQuestion above)
    {
        IReadOnlyList<JsonElement> records = record.ListOf("followups");
        if (records.Count > 0 && record.PartOf("type") is not null)
            throw Not(WizardProblemKind.WrongFollowUp);

        HashSet<string> offered = LabelsOf(above.Options);
        List<WizardQuestion> followUps = records.Select(followUp => ReadFollowUp(followUp, above.Section)).ToList();
        return followUps.All(followUp => followUp.When.All(offered.Contains)) ? followUps : throw Not(WizardProblemKind.WrongFollowUp);
    }

    /// <summary>Reads a follow-up of a question in <paramref name="section" />.</summary>
    private WizardQuestion ReadFollowUp(JsonElement record, string section)
    {
        List<string> when = record.ListOf("when").Select(WizardJsonExtensions.ReadWords).ToList();
        if (record.PartOf("type") is not null || record.ListOf("followups").Count > 0)
            throw Not(WizardProblemKind.WrongFollowUp);

        return ReadQuestion(record, section) with { When = when };
    }

    private WizardQuestion ReadQuestion(JsonElement record, string section)
    {
        if (record.ValueKind != JsonValueKind.Object)
            throw WizardJsonExtensions.Wrong();

        WizardQuestionKind kind = KindOf(record);
        bool isTypingAllowed = kind != WizardQuestionKind.Table && record.FlagOf("custom", true);
        IReadOnlyList<WizardOption> options = kind == WizardQuestionKind.Number ? [] : ReadOptions(record, kind);
        if (kind != WizardQuestionKind.Number && options.Count == 0 && (!isTypingAllowed || record.PartOf("options") is null))
            throw Not(WizardProblemKind.MissingOptions);

        WizardRange? range = kind == WizardQuestionKind.Number ? ReadRange(record) : null;
        HashSet<string> offered = LabelsOf(options);
        (List<WizardEvidence> evidence, List<WizardPopup> popups) = WizardEvidenceReader.ReadAll(record);
        WizardQuestion question = new(RequireId(record, _ids), section, RequireWords(record, "title"), kind)
        {
            Question = record.FilledWordsOf("question"),
            Context = record.FilledWordsOf("context"),
            Options = options,
            IsTypingAllowed = isTypingAllowed,
            TypedLabel = record.FilledWordsOf("customLabel"),
            IsSkippable = record.FlagOf("skip", true),
            Recommended = kind is WizardQuestionKind.Choice or WizardQuestionKind.Bracket ? ReadRecommended(record, offered) : null,
            RecommendedNumber = kind is WizardQuestionKind.Number or WizardQuestionKind.Table ? ReadRecommendedNumber(record, range) : null,
            RecommendedOrder = kind == WizardQuestionKind.Ranking && record.PartOf("recommend") is not null ? record.ListOf("recommend").Select(WizardJsonExtensions.ReadWords).ToList() : null,
            Because = record.FilledWordsOf("because"),
            Range = range,
            Lines = kind == WizardQuestionKind.Table ? ReadLines(record, offered) : [],
            Evidence = evidence,
            Popups = popups,
            Links = record.ListOf("links").Select(ReadLink).ToList(),
        };
        return question.RecommendedOrder is { } order && !question.IsWholeOrder(order) ? throw Not(WizardProblemKind.WrongRecommendation) : question;
    }

    private static WizardQuestionKind KindOf(JsonElement record) => record.WordsOf("type") switch
    {
        null => WizardQuestionKind.Choice,
        WizardFormat.TYPE_TABLE => WizardQuestionKind.Table,
        WizardFormat.TYPE_NUMBER => WizardQuestionKind.Number,
        WizardFormat.TYPE_RANKING => WizardQuestionKind.Ranking,
        WizardFormat.TYPE_BRACKET => WizardQuestionKind.Bracket,
        _ => throw Not(WizardProblemKind.UnknownType),
    };

    /// <summary>Reads the options of a question of <paramref name="kind" />, as many as that takes.</summary>
    private static List<WizardOption> ReadOptions(JsonElement record, WizardQuestionKind kind)
    {
        IReadOnlyList<JsonElement> options = record.ListOf("options");
        switch (kind)
        {
            case WizardQuestionKind.Ranking when options.Count is < MIN_RANKING or > MAX_RANKING:
                throw Not(WizardProblemKind.WrongRanking);
            case WizardQuestionKind.Bracket when options.Count is < MIN_BRACKET or > WizardFormat.MAX_BRACKET:
                throw Not(WizardProblemKind.WrongBracket);
            case WizardQuestionKind.Choice or WizardQuestionKind.Table when options.Count(option => option.ValueKind == JsonValueKind.Object) > MAX_CARDS:
                throw Not(WizardProblemKind.TooManyCards);
        }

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

    private static HashSet<string> LabelsOf(IReadOnlyList<WizardOption> options) => options.Select(option => option.Label).ToHashSet();

    /// <summary>The option recommended for a question or row, one of those labelled <paramref name="offered" />; null for none.</summary>
    private static string? ReadRecommended(JsonElement record, HashSet<string> offered) =>
        record.WordsOf("recommend") is not { } label ? null : offered.Contains(label) ? label : throw Not(WizardProblemKind.WrongRecommendation);

    /// <summary>The number recommended, in <paramref name="range" />, moved to its nearest step; null for none. A question without a range takes none.</summary>
    private static decimal? ReadRecommendedNumber(JsonElement record, WizardRange? range)
    {
        if (record.PartOf("recommend") is null)
            return null;

        return record.NumberOf("recommend") is { } number && range is not null && number >= range.Min && number <= range.Max
            ? range.NearestTo(number)
            : throw Not(WizardProblemKind.WrongRecommendation);
    }

    /// <summary>Reads the rows of a question whose options are labelled <paramref name="offered" />.</summary>
    private static List<WizardLine> ReadLines(JsonElement record, HashSet<string> offered)
    {
        IReadOnlyList<JsonElement> rows = record.ListOf("items");
        if (rows.Count == 0 || record.ListOf("options").Any(option => option.ValueKind == JsonValueKind.Object))
            throw Not(WizardProblemKind.WrongRows);

        HashSet<string> ids = new();
        return rows.Select(row => new WizardLine(RequireId(row, ids), RequireWords(row, "label"))
        {
            Note = row.FilledWordsOf("note"),
            Recommended = ReadRecommended(row, offered),
            Because = row.FilledWordsOf("because"),
        }).ToList();
    }

    private static WizardLink ReadLink(JsonElement link)
    {
        string address = link.FilledWordsOf("url") ?? throw WizardJsonExtensions.Wrong();
        return new WizardLink(link.FilledWordsOf("label") ?? address, address.IsWebAddress() ? address.Trim() : null);
    }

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
