using System.Buffers;
using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace Hasana.Domain.WizardRounds;

/// <summary>Writes answers files in the format in which the Decision Wizard saves a round with its answers.</summary>
public sealed class WizardAnswersWriter
{
    private const string MOMENT_FORMAT = "yyyy-MM-dd'T'HH:mm:ss.fff'Z'";

    private static readonly JsonWriterOptions OPTIONS = new() { Indented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private readonly Utf8JsonWriter _json;
    private readonly WizardFinish _finish;

    private WizardAnswersWriter(Utf8JsonWriter json, WizardFinish finish)
    {
        _json = json;
        _finish = finish;
    }

    /// <summary>The answers file of <paramref name="finish" />: its facts, every question with its answer, open ones too, and the round as its file has it.</summary>
    public static string Write(WizardFinish finish)
    {
        ArrayBufferWriter<byte> text = new();
        using (Utf8JsonWriter json = new(text, OPTIONS))
            new WizardAnswersWriter(json, finish).Write();

        return Encoding.UTF8.GetString(text.WrittenSpan);
    }

    private void Write()
    {
        _json.WriteStartObject();
        WriteFacts();
        _json.WriteStartArray("answers");
        foreach (WizardQuestion question in _finish.Round.Questions)
            WriteQuestion(question);

        _json.WriteEndArray();
        _json.WritePropertyName("round");
        _json.WriteRawValue(_finish.Source);
        _json.WriteEndObject();
    }

    private void WriteFacts()
    {
        string moment = _finish.At.UtcDateTime.ToString(MOMENT_FORMAT, CultureInfo.InvariantCulture);
        int total = _finish.Round.Questions.Count;
        int answered = _finish.Replies.CountIn(_finish.Round);
        _json.WriteStartObject("meta");
        _json.WriteString("tool", WizardFormat.TOOL);
        _json.WriteString("wizard_version", WizardFormat.VERSION);
        _json.WriteString("wizard_title", _finish.Round.Title);
        _json.WriteString("exported_at", moment);
        _json.WriteNumber("total", total);
        _json.WriteNumber("answered", answered);
        _json.WriteNumber("open", total - answered);
        _json.WriteStartObject("answered_by");
        _json.WriteNumber("id", _finish.PersonId);
        _json.WriteString("name", _finish.PersonName);
        _json.WriteEndObject();
        _json.WriteString("finished_at", moment);
        if (_finish.IsByAgent)
            _json.WriteBoolean(WizardFormat.FINISHED_BY_AGENT, true);

        _json.WriteEndObject();
    }

    private void WriteQuestion(WizardQuestion question)
    {
        _json.WriteStartObject();
        _json.WriteString("id", question.Id);
        _json.WriteString("section", question.Section);
        WriteWords(question);
        if (question.Kind == WizardQuestionKind.Table)
            WriteLines(question);
        else
            WriteAnswer(question, _finish.Replies.Of(question.Id));

        WriteExtras(_finish.Replies.Of(question.Id));
        if (question.FollowUps.Count > 0)
            WriteFollowUps(question);

        _json.WriteEndObject();
    }

    private void WriteWords(WizardQuestion question)
    {
        _json.WriteString("issue", question.Title);
        if (question.Question is { } words)
            _json.WriteString("question", words);
    }

    private void WriteAnswer(WizardQuestion question, WizardReply reply)
    {
        _json.WriteString("status", StatusOf(reply));
        if (reply.Order is { } order)
        {
            WriteLabels("answer", order);
            return;
        }

        if (reply.Number is not { } number)
        {
            _json.WriteString("answer", reply.Words ?? string.Empty);
            WriteMatches(question, reply);
            return;
        }

        _json.WriteNumber("answer", number);
        if (question.Range?.Unit is { } unit)
            _json.WriteString("unit", unit);
    }

    private static string StatusOf(WizardReply reply) => reply switch
    {
        { Typed: not null } => WizardFormat.STATUS_TYPED,
        { Order: not null } => WizardFormat.STATUS_RANKED,
        { IsAnswered: true } => WizardFormat.STATUS_PICKED,
        _ => WizardFormat.STATUS_OPEN,
    };

    /// <summary>Writes the matches of a bracket that <paramref name="reply" /> played, to its end or not.</summary>
    private void WriteMatches(WizardQuestion question, WizardReply reply)
    {
        if (reply.Winners.Count == 0)
            return;

        _json.WriteStartArray("matches");
        foreach (WizardMatch match in WizardBracket.Play(question.Options, reply.Winners)!.Played)
        {
            _json.WriteStartObject();
            _json.WriteNumber("round", match.Round);
            WriteLabels("pair", [match.First, match.Second]);
            _json.WriteString("winner", match.Winner);
            _json.WriteEndObject();
        }

        _json.WriteEndArray();
    }

    private void WriteLabels(string name, IEnumerable<string> labels)
    {
        _json.WriteStartArray(name);
        foreach (string label in labels)
            _json.WriteStringValue(label);

        _json.WriteEndArray();
    }

    private void WriteLines(WizardQuestion question)
    {
        _json.WriteString("status", WizardFormat.STATUS_TABLE);
        _json.WriteNumber("answered_items", question.Lines.Count(line => _finish.Replies.Of(question.Id, line.Id).IsAnswered));
        _json.WriteNumber("total_items", question.Lines.Count);
        _json.WriteStartArray("items");
        foreach (WizardLine line in question.Lines)
        {
            WizardReply reply = _finish.Replies.Of(question.Id, line.Id);
            _json.WriteStartObject();
            _json.WriteString("id", line.Id);
            _json.WriteString("label", line.Label);
            _json.WriteString("answer", reply.Words ?? string.Empty);
            _json.WriteString("comment", reply.Note);
            WriteMark(reply);
            _json.WriteEndObject();
        }

        _json.WriteEndArray();
    }

    private void WriteFollowUps(WizardQuestion question)
    {
        HashSet<string> opened = _finish.Replies.OpenedBy(question).Select(followUp => followUp.Id).ToHashSet();
        _json.WriteStartArray("followups");
        foreach (WizardQuestion followUp in question.FollowUps)
        {
            _json.WriteStartObject();
            _json.WriteString("id", followUp.Id);
            WriteWords(followUp);
            if (opened.Contains(followUp.Id))
            {
                WriteAnswer(followUp, _finish.Replies.Of(followUp.Id));
                WriteExtras(_finish.Replies.Of(followUp.Id));
            }
            else
            {
                _json.WriteString("status", WizardFormat.STATUS_NOT_NEEDED);
                _json.WriteString("answer", string.Empty);
            }

            _json.WriteEndObject();
        }

        _json.WriteEndArray();
    }

    /// <summary>Writes what <paramref name="reply" /> says beside the answer: its note, and that an Agent gave it.</summary>
    private void WriteExtras(WizardReply reply)
    {
        if (reply.Note.Length > 0)
            _json.WriteString("comment", reply.Note);

        WriteMark(reply);
    }

    private void WriteMark(WizardReply reply)
    {
        if (reply.IsByAgent)
            _json.WriteBoolean(WizardFormat.BY_AGENT, true);
    }
}
