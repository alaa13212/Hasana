using System.Text.Json.Serialization;
using Hasana.Application.Attachments;
using Hasana.Application.Validation;

namespace Hasana.Application.TaskTemplates;

/// <summary>A file or link on a task of a Task template, as it is saved: the id of one uploaded for the template or on it already, or the address of a new link.</summary>
public sealed record TemplateFile(string Name, long? AttachmentId = null, string? Url = null)
{
    /// <summary>Whether it is an attachment or a link that can be attached.</summary>
    [JsonIgnore]
    public bool IsValid => AttachmentId is not null || Url is not null && RefusalRules.Check(ToLinkForm()).Count == 0;

    /// <summary>The link to attach.</summary>
    public NewLinkForm ToLinkForm() => new() { Url = Url ?? string.Empty, Name = Name };
}
