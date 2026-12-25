using System.Text.Json.Serialization;
using Hasana.Application.Attachments;
using Hasana.Application.Validation;

namespace Hasana.Application.Forms;

/// <summary>
///     A file or link in the answer to a question for files: the id of a file the sender uploaded for the Form, the seal someone without an account got for theirs, or the address of a link, and the
///     name it shows.
/// </summary>
public sealed record AnswerFile(string Name, long? AttachmentId = null, string? Url = null, string? Seal = null)
{
    /// <summary>Whether it is an uploaded file.</summary>
    [JsonIgnore]
    public bool IsUpload => AttachmentId is not null || Seal is not null;

    /// <summary>Whether it is either one uploaded file or a link that can be attached.</summary>
    [JsonIgnore]
    public bool IsValid => IsUpload ? Url is null && (AttachmentId is null || Seal is null) : Url is not null && RefusalRules.Check(ToLinkForm()).Count == 0;

    /// <summary>The link to attach.</summary>
    public NewLinkForm ToLinkForm() => new() { Url = Url ?? string.Empty, Name = Name };
}
