using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json;
using Hasana.Domain.Attachments;
using Hasana.Domain.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.WizardRounds;

/// <summary>What makes an attachment the answers file Hasana wrote when whoever added it finished a Wizard round.</summary>
[Index(nameof(RoundId))]
public sealed class WizardAnswersFile : IWorkRecord
{
    [Key, ForeignKey(nameof(Attachment))] public long AttachmentId { get; set; }

    /// <summary>The id of the attachment that is the round; null once that is purged.</summary>
    public long? RoundId { get; set; }

    /// <summary>How many questions of the round it answers whole.</summary>
    public int Answered { get; set; }

    /// <summary>Whether the Agent of whoever added it finished it for them.</summary>
    public bool IsByAgent { get; set; }

    /// <summary>The answers it holds, as JSON.</summary>
    [Column(TypeName = "jsonb")] public string Replies { get; set; } = string.Empty;

    public Attachment Attachment { get; set; } = null!;

    public Attachment? Round { get; set; }

    /// <summary>The name of the file with the answers of the person with <paramref name="personId" /> to the round in the file called <paramref name="roundName" />.</summary>
    public static string NameFor(string roundName, long personId) => AttachmentName.WithEnding(Path.GetFileNameWithoutExtension(roundName), $".{personId.ToInvariantString()}.json");

    /// <summary>The record of a file holding <paramref name="replies" />, <paramref name="answered" /> of whose questions are whole.</summary>
    public static WizardAnswersFile Of(WizardReplies replies, int answered) => new() { Answered = answered, Replies = JsonSerializer.Serialize(replies.All) };

    public IReadOnlyList<WizardReply> ReadReplies() => JsonSerializer.Deserialize<IReadOnlyList<WizardReply>>(Replies)!;
}
