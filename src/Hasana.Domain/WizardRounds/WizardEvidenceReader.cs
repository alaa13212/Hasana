using System.Text.Json;
using Hasana.Domain.Extensions;

namespace Hasana.Domain.WizardRounds;

/// <summary>Reads the evidence of a question, ending at the first piece that could only be half shown.</summary>
internal static class WizardEvidenceReader
{
    /// <summary>The popups of the question <paramref name="record" />, which has one by itself or a list of them; those with nothing in them are left out.</summary>
    public static List<WizardPopup> ReadPopups(JsonElement record)
    {
        IReadOnlyList<JsonElement> popups = record.PartOf("extra", JsonValueKind.Object) is { } single ? [single] : record.ListOf("extra");
        return popups.Select(ReadPopup).Where(popup => popup.Evidence.Count > 0).ToList();
    }

    /// <summary>Reads one piece of evidence.</summary>
    public static WizardEvidence Read(JsonElement piece)
    {
        if (piece.ValueKind != JsonValueKind.Object)
            throw WizardJsonExtensions.Wrong();

        return piece.WordsOf("kind") switch
        {
            WizardFormat.EVIDENCE_TEXT => Says(piece, WizardEvidenceKind.Text),
            WizardFormat.EVIDENCE_NOTE => Says(piece, WizardEvidenceKind.Note),
            WizardFormat.EVIDENCE_STAKE => Says(piece, WizardEvidenceKind.Stake),
            WizardFormat.EVIDENCE_QUOTE => Says(piece, WizardEvidenceKind.Quote) with { Source = piece.FilledWordsOf("src") },
            WizardFormat.EVIDENCE_CODE => Says(piece, WizardEvidenceKind.Code) with { Source = piece.FilledWordsOf("src") },
            WizardFormat.EVIDENCE_TABLE => ReadTable(piece),
            WizardFormat.EVIDENCE_PICTURE => ReadPicture(piece),
            _ => throw Wrong(),
        };
    }

    private static WizardPopup ReadPopup(JsonElement popup) =>
        popup.ValueKind == JsonValueKind.Object ? new WizardPopup(popup.FilledWordsOf("label"), popup.ListOf("blocks").Select(Read).ToList()) : throw WizardJsonExtensions.Wrong();

    private static WizardEvidence Says(JsonElement piece, WizardEvidenceKind kind) => new(kind, piece.FilledWordsOf("text") ?? throw Wrong());

    private static WizardEvidence ReadTable(JsonElement piece)
    {
        List<string> columns = piece.ListOf("columns").Select(ReadCell).ToList();
        List<IReadOnlyList<string>> rows = piece.ListOf("rows").Select(ReadRow).ToList();
        if (columns.Count == 0 || rows.Any(row => row.Count != columns.Count))
            throw Wrong();

        return new WizardEvidence(WizardEvidenceKind.Table, piece.FilledWordsOf("title") ?? string.Empty) { Columns = columns, Rows = rows };
    }

    private static IReadOnlyList<string> ReadRow(JsonElement row) => row.ValueKind == JsonValueKind.Array ? row.EnumerateArray().Select(ReadCell).ToList() : throw Wrong();

    private static string ReadCell(JsonElement cell) => cell.ValueKind switch
    {
        JsonValueKind.Null => string.Empty,
        JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False => cell.GetRawText(),
        _ => cell.ReadWords(),
    };

    private static WizardEvidence ReadPicture(JsonElement piece)
    {
        string address = piece.FilledWordsOf("src")?.Trim() ?? throw Wrong();
        WizardEvidence picture = new(WizardEvidenceKind.Picture, piece.FilledWordsOf("text") ?? string.Empty);
        if (address.IsPictureData())
            return picture with { Picture = address };

        return address.IsWebAddress() ? picture with { Address = address } : throw Wrong();
    }

    private static WizardFileException Wrong() => new(new WizardProblem(WizardProblemKind.WrongEvidence));
}
