using System.Text.Json;
using Hasana.Domain.Extensions;

namespace Hasana.Domain.WizardRounds;

/// <summary>Tells what a JSON file is to the Decision Wizard.</summary>
public static class WizardFileReader
{
    /// <summary>Reads <paramref name="text" /> whole: a round or answers with nothing left out, or why it is neither when it looks like a round.</summary>
    public static WizardFile Read(string text)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(text);
            return Read(document.RootElement);
        }
        catch (JsonException)
        {
            return WizardFile.NONE;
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
