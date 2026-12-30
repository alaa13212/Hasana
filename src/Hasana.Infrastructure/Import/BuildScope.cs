using System.Text.Json.Nodes;
using Hasana.Domain.Attachments;
using Hasana.Domain.Calendar;
using Hasana.Domain.Extensions;
using Hasana.Domain.Localisation;
using Hasana.Domain.Projects;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.Import;

/// <summary>What building the tasks and Task templates of one crawled project needs to know: what is brought in, the project made for it, and the ids of what they refer to.</summary>
internal sealed class BuildScope
{
    private readonly Dictionary<long, int> _homePositions = new();

    private readonly Dictionary<string, string> _parentGids = new();

    /// <summary>What the load brings in.</summary>
    public required ImportSource Source { get; init; }

    public required long StarterId { get; init; }

    public required DateTimeOffset Now { get; init; }

    public required WorkingCalendar Calendar { get; init; }

    /// <summary>The organisation's language, in which Hasana writes words of its own among what arrives.</summary>
    public required Language Language { get; init; }

    public required long ProjectId { get; init; }

    public required ProjectKind ProjectKind { get; init; }

    public required long TeamId { get; init; }

    public required IReadOnlyDictionary<string, long> SectionIds { get; init; }

    public required IReadOnlyDictionary<string, FieldMap> Fields { get; init; }

    /// <summary>The ids of the people by the Asana ids of their users.</summary>
    public IReadOnlyDictionary<string, long> People { get; set; } = new Dictionary<string, long>();

    /// <summary>The ids of the people the texts of the tasks about to be built mention and the crawl lists, by the Asana ids of their users.</summary>
    public IReadOnlyDictionary<string, long> Mentioned { get; set; } = new Dictionary<string, long>();

    /// <summary>The ids of the people among those of the approvals of the tasks about to be built who are not deactivated.</summary>
    public IReadOnlySet<long> ActiveApprovers { get; set; } = new HashSet<long>();

    /// <summary>The ids of the tags by their Asana ids.</summary>
    public IReadOnlyDictionary<string, long> Tags { get; set; } = new Dictionary<string, long>();

    /// <summary>The files copied for the attachments about to be built, by the Asana ids of the attachments.</summary>
    public IReadOnlyDictionary<string, StoredFile> Files { get; set; } = new Dictionary<string, StoredFile>();

    /// <summary>Ids kept for the attachments about to be built, at least one for each.</summary>
    public Queue<long> AttachmentIds { get; set; } = new();

    /// <summary>The Asana ids of the milestones the Import report of the load lists as made tasks.</summary>
    public HashSet<string> ReportedMilestones { get; } = new();

    /// <summary>The lost durations the report lists already, by the Asana ids of their tasks and the ids of their fields.</summary>
    public HashSet<(string Gid, long FieldId)> ReportedDurations { get; } = new();

    /// <summary>The Asana ids of the tasks the load has made so far; a task in several lists may be made more than once.</summary>
    public HashSet<string> MadeGids { get; } = new();

    /// <summary>The lists about the tasks about to be built that Asana refused the latest crawl, by the Asana ids of the tasks.</summary>
    public ILookup<string, RefusedList> RefusedLists { get; set; } = Enumerable.Empty<RefusedList>().ToLookup(list => list.Gid);

    /// <summary>The <paramref name="writing" /> of <paramref name="node" /> as Markdown, with the people it mentions and the attachments of the node built so far.</summary>
    public string MarkdownOf(TaskNode node, AsanaWriting writing) => MarkdownOf(writing, node.ArrivedAttachments);

    /// <summary><paramref name="writing" /> as Markdown, with the people it mentions and the attachments among <paramref name="arrived" />, by Asana id.</summary>
    public string MarkdownOf(AsanaWriting writing, IReadOnlyDictionary<string, Attachment> arrived) => AsanaAttachmentLinks.ToHasana(AsanaText.ToMarkdown(writing, Mentioned), arrived);

    /// <summary>The attachment, on nothing yet, that <paramref name="listed" />, an attachment in Asana, becomes; null when its file was not copied or it links to no web address.</summary>
    public Attachment? AttachmentOf(JsonObject listed)
    {
        string? gid = listed.GidOf();
        Attachment attachment = new() { Name = AttachmentName.Clean(listed["name"].AsText() ?? gid ?? string.Empty), AddedById = StarterId, AddedAt = listed["created_at"].AsMoment() ?? Now };
        if (AsanaKinds.IsKeptByAsana(listed))
        {
            if (gid is null || !Files.TryGetValue(gid, out StoredFile file))
                return null;

            attachment.StorageKey = file.Key;
            attachment.Size = file.Size;
            attachment.Scan = file.Scan;
        }
        else
        {
            string? address = (listed["view_url"].AsText() ?? listed["permanent_url"].AsText() ?? listed["download_url"].AsText())?.Trim();
            if (address is null || address.Length > Attachment.MAX_URL_LENGTH || !address.IsWebAddress())
                return null;

            attachment.Url = address;
        }

        attachment.Id = AttachmentIds.Dequeue();
        return attachment;
    }

    /// <summary>Places the subtask <paramref name="gid" /> under the made task <paramref name="parentGid" />, both Asana ids; false when the project has it under another task.</summary>
    public bool TryPlaceUnder(string gid, string parentGid) => _parentGids.TryAdd(gid, parentGid) || _parentGids[gid] == parentGid;

    /// <summary>Whether the project has the subtask <paramref name="gid" /> under a made task other than <paramref name="parentGid" />, both Asana ids.</summary>
    public bool IsPlacedElsewhere(string gid, string parentGid) => _parentGids.TryGetValue(gid, out string? placed) && placed != parentGid;

    /// <summary>The next place among the tasks of the section with <paramref name="sectionId" /> (none for no section), counting from 1.</summary>
    public int NextHomePosition(long? sectionId)
    {
        long key = sectionId ?? 0;
        int position = _homePositions.GetValueOrDefault(key) + 1;
        _homePositions[key] = position;
        return position;
    }
}
