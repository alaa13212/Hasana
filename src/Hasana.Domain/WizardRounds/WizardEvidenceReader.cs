using System.Text.Json;
using Hasana.Domain.Attachments;
using Hasana.Domain.Extensions;

namespace Hasana.Domain.WizardRounds;

/// <summary>Reads the evidence of a question, ending at the first piece that could only be half shown.</summary>
internal static class WizardEvidenceReader
{
    /// <summary>The most pieces of evidence a question has, those of its popups included.</summary>
    private const int MAX_PIECES = 50;

    /// <summary>Reads the evidence and the popups of the question <paramref name="record" />.</summary>
    public static (List<WizardEvidence> Evidence, List<WizardPopup> Popups) ReadAll(JsonElement record)
    {
        List<WizardEvidence> evidence = ReadPieces(record, "detail");
        List<WizardPopup> popups = ReadPopups(record);
        return evidence.Count + popups.Sum(popup => popup.Evidence.Count) <= MAX_PIECES ? (evidence, popups) : throw Wrong();
    }

    /// <summary>The popups of the question <paramref name="record" />, which has one by itself or a list of them; those with nothing in them are left out.</summary>
    private static List<WizardPopup> ReadPopups(JsonElement record)
    {
        IReadOnlyList<JsonElement> popups = record.PartOf("extra", JsonValueKind.Object) is { } single ? [single] : record.ListOf("extra");
        return popups.Select(ReadPopup).Where(popup => popup.Evidence.Count > 0).ToList();
    }

    /// <summary>The pieces of evidence in the list called <paramref name="name" />; those with nothing in them are left out.</summary>
    private static List<WizardEvidence> ReadPieces(JsonElement record, string name) => record.ListOf(name).Select(Read).OfType<WizardEvidence>().ToList();

    /// <summary>Reads one piece of evidence; null when it has neither words nor a source.</summary>
    private static WizardEvidence? Read(JsonElement piece)
    {
        if (piece.ValueKind != JsonValueKind.Object)
            throw WizardJsonExtensions.Wrong();

        return piece.WordsOf("kind") switch
        {
            WizardFormat.EVIDENCE_TEXT => Says(piece, WizardEvidenceKind.Text),
            WizardFormat.EVIDENCE_NOTE => Says(piece, WizardEvidenceKind.Note),
            WizardFormat.EVIDENCE_STAKE => Says(piece, WizardEvidenceKind.Stake),
            WizardFormat.EVIDENCE_QUOTE => Says(piece, WizardEvidenceKind.Quote),
            WizardFormat.EVIDENCE_CODE => Says(piece, WizardEvidenceKind.Code),
            WizardFormat.EVIDENCE_TABLE => ReadTable(piece),
            WizardFormat.EVIDENCE_PICTURE => ReadPicture(piece),
            _ => throw Wrong(),
        };
    }

    private static WizardPopup ReadPopup(JsonElement popup) =>
        popup.ValueKind == JsonValueKind.Object ? new WizardPopup(popup.FilledWordsOf("label"), ReadPieces(popup, "blocks")) : throw WizardJsonExtensions.Wrong();

    private static WizardEvidence? Says(JsonElement piece, WizardEvidenceKind kind)
    {
        string? source = piece.FilledWordsOf("src");
        if (piece.FilledWordsOf("text") is { } text)
            return new WizardEvidence(kind, text) { Source = kind is WizardEvidenceKind.Quote or WizardEvidenceKind.Code ? source : null };

        return source is null ? null : throw Wrong();
    }

    private static WizardEvidence ReadTable(JsonElement piece)
    {
        List<string> columns = piece.ListOf("columns").Select(ReadCell).ToList();
        IReadOnlyList<JsonElement> listed = piece.ListOf("rows");
        if (!TableLimits.VIEWER.Allows(listed.Count + 1, columns.Count))
            throw Wrong();

        List<IReadOnlyList<string>> rows = listed.Select(ReadRow).ToList();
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

    private static WizardEvidence? ReadPicture(JsonElement piece)
    {
        string? text = piece.FilledWordsOf("text");
        if (piece.FilledWordsOf("src")?.Trim() is not { } address)
            return text is null ? null : throw Wrong();

        WizardEvidence picture = new(WizardEvidenceKind.Picture, text ?? string.Empty);
        if (address.IsPictureData())
            return picture with { Picture = address };

        return address.IsWebAddress() ? picture with { Address = address } : throw Wrong();
    }

    private static WizardFileException Wrong() => new(new WizardProblem(WizardProblemKind.WrongEvidence));
}
