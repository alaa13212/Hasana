using System.Text.Json.Serialization;

namespace Hasana.Server.Client.Offline;

/// <summary>What a text typed without a connection is.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<UnsentKind>))]
public enum UnsentKind
{
    TaskDescription,
    ProjectDescription,
    GoalDescription,
    ProjectTemplateDescription,
    TemplateTaskDescription,
    PrivateNoteTitle,
    PrivateNoteText,
}
