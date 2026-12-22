using Hasana.Domain.Calendar;
using Hasana.Domain.Projects;

namespace Hasana.Infrastructure.Import;

/// <summary>What building the tasks of one crawled project needs to know: the load, the project made for it, what the Import report says it is about, and the ids of what the tasks refer to.</summary>
internal sealed class BuildScope
{
    private readonly Dictionary<long, int> _homePositions = new();

    public required long LoadId { get; init; }

    public required long StarterId { get; init; }

    public required DateTimeOffset Now { get; init; }

    public required WorkingCalendar Calendar { get; init; }

    public required long ProjectId { get; init; }

    public required string ProjectGid { get; init; }

    public required ProjectKind ProjectKind { get; init; }

    /// <summary>What the Import report entries of the tasks are about.</summary>
    public required ImportReportSource ReportSource { get; init; }

    public required long TeamId { get; init; }

    public required IReadOnlyDictionary<string, long> SectionIds { get; init; }

    public required IReadOnlyDictionary<string, FieldMap> Fields { get; init; }

    /// <summary>The ids of the people by the Asana ids of their users.</summary>
    public IReadOnlyDictionary<string, long> People { get; set; } = new Dictionary<string, long>();

    /// <summary>The ids of the people among those of the approvals of the tasks about to be built who are not deactivated.</summary>
    public IReadOnlySet<long> ActiveApprovers { get; set; } = new HashSet<long>();

    /// <summary>The ids of the tags by their Asana ids.</summary>
    public IReadOnlyDictionary<string, long> Tags { get; set; } = new Dictionary<string, long>();

    /// <summary>The files copied for the attachments about to be built, by the Asana ids of the attachments.</summary>
    public IReadOnlyDictionary<string, StoredFile> Files { get; set; } = new Dictionary<string, StoredFile>();

    /// <summary>The next place among the tasks of the section with <paramref name="sectionId" /> (none for no section), counting from 1.</summary>
    public int NextHomePosition(long? sectionId)
    {
        long key = sectionId ?? 0;
        int position = _homePositions.GetValueOrDefault(key) + 1;
        _homePositions[key] = position;
        return position;
    }
}
