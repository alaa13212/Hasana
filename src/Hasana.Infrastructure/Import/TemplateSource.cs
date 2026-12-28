namespace Hasana.Infrastructure.Import;

/// <summary>A crawled task template: its Asana id, the name it arrives with, and its task and subtasks, a link among their attachments with its address where Asana gave it; and the stored items its files are among.</summary>
internal sealed record TemplateSource(string Gid, string Name, IReadOnlyList<TemplateNode> Outline, StoredRawItems Items);
