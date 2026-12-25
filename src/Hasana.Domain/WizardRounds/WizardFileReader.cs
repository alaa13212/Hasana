using System.Text.Json;
using Hasana.Domain.Extensions;

namespace Hasana.Domain.WizardRounds;

/// <summary>Tells what a JSON file is to the Decision Wizard.</summary>
public static class WizardFileReader
{
    /// <summary>How deep the parts of a round may be nested in each other.</summary>
    private const int MAX_ROUND_DEPTH = 64;

    /// <summary>How deep those of an answers file may be, which holds its round one level down.</summary>
    private const int MAX_ANSWERS_DEPTH = MAX_ROUND_DEPTH + 1;

    /// <summary>Reads <paramref name="text" /> whole: a round or answers with nothing left out, or why it is neither when it looks like a round.</summary>
    public static WizardFile Read(string text) =>
        TryRead(text, MAX_ROUND_DEPTH) ?? (TryRead(text, MAX_ANSWERS_DEPTH) is { Round: null } deeper ? deeper : WizardFile.NONE);

    /// <summary>Everything <paramref name="text" /> has to be rid of to be a round: what is wrong with the file as a whole, then the first thing wrong with each question; none for a round.</summary>
    public static IReadOnlyList<WizardProblem> FindProblems(string text)
    {
        switch (Read(text))
        {
            case { Round: not null }:
                return [];
            case { Problem: { Kind: WizardProblemKind.Backup or WizardProblemKind.Brainstorm or WizardProblemKind.BareList } whole }:
                return [whole];
            case { Problem: { } first }:
                using (JsonDocument document = Parse(text, MAX_ROUND_DEPTH))
                    return new WizardRoundReader(document.RootElement).FindProblems() is [_, ..] found ? found : [first];
            default:
                return [new WizardProblem(IsJson(text) ? WizardProblemKind.NotRound : WizardProblemKind.NotJson)];
        }
    }

    private static JsonDocument Parse(string text, int maxDepth) => JsonDocument.Parse(text, new JsonDocumentOptions { MaxDepth = maxDepth });

    private static bool IsJson(string text)
    {
        try
        {
            using JsonDocument document = Parse(text, MAX_ROUND_DEPTH);
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    /// <summary>As <see cref="Read(string)" />; null when it is no JSON, or is nested over <paramref name="maxDepth" />.</summary>
    private static WizardFile? TryRead(string text, int maxDepth)
    {
        try
        {
            using JsonDocument document = Parse(text, maxDepth);
            return Read(document.RootElement);
        }
        catch (JsonException)
        {
            return null;
        }
        catch (WizardFileException wrong)
        {
            return new WizardFile(Problem: wrong.Problem);
        }
    }

    private static WizardFile Read(JsonElement root)
    {
        if (root.ValueKind == JsonValueKind.Array)
            return root.EnumerateArray().Any(IsQuestion) ? throw Not(WizardProblemKind.BareList) : WizardFile.NONE;

        if (root.PartOf("meta") is { } meta)
        {
            if (meta.Says("kind", WizardFormat.BACKUP) && root.PartOf("rounds", JsonValueKind.Array) is not null)
                throw Not(WizardProblemKind.Backup);

            if (meta.Says("kind", WizardFormat.BRAINSTORM))
                throw Not(WizardProblemKind.Brainstorm);

            if (meta.Says("tool", WizardFormat.TOOL) && root.PartOf("answers", JsonValueKind.Array) is not null)
                return new WizardFile(Answers: WizardAnswersReader.Read(root));
        }

        JsonElement? config = root.PartOf("config", JsonValueKind.Object);
        JsonElement? questions = root.PartOf("questions", JsonValueKind.Array);
        if (config?.Says("kind", WizardFormat.BRAINSTORM) == true || config is not null && questions is null && (root.PartOf("hold") ?? root.PartOf("ideas")) is not null)
            throw Not(WizardProblemKind.Brainstorm);

        return questions is { } asked && (config is not null || asked.EnumerateArray().Any(IsQuestion)) ? new WizardFile(new WizardRoundReader(root).Read()) : WizardFile.NONE;
    }

    /// <summary>Whether <paramref name="item" /> looks like a question of a round.</summary>
    private static bool IsQuestion(JsonElement item) => item.PartOf("section") is not null && item.PartOf("title") is not null;

    private static WizardFileException Not(WizardProblemKind kind) => new(new WizardProblem(kind));
}
