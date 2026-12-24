using System.Text.Json.Serialization;
using Hasana.Application.Attachments;
using Hasana.Application.Validation;

namespace Hasana.Application.Forms;

/// <summary>A file or link in the answer to a question for files: the id of a file the sender uploaded for the Form, or the address of a link, and the name it shows.</summary>
public sealed record AnswerFile(string Name, long? AttachmentId = null, string? Url = null)
{
    /// <summary>Whether it is either an uploaded file or a link that can be attached.</summary>
    [JsonIgnore]
    public bool IsValid => AttachmentId is null ? Url is not null && RefusalRules.Check(ToLinkForm()).Count == 0 : Url is null;

    /// <summary>The link to attach.</summary>
    public NewLinkForm ToLinkForm() => new() { Url = Url ?? string.Empty, Name = Name };
}
