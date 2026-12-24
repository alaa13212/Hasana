using Hasana.Domain.Import;
using System.ComponentModel.DataAnnotations;
using Hasana.Domain.Names;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Tasks;

/// <summary>A short label of the workspace that projects list and their tasks carry; no two share a name, ignoring case.</summary>
[Index(nameof(ImportLoadId), nameof(AsanaGid))]
public sealed class Tag : IWorkRecord, IImported
{
    public long Id { get; set; }

    [StringLength(DisplayName.MAX_LENGTH)] public string Name { get; set; } = string.Empty;

    public TagColour Colour { get; set; }

    public long? ImportLoadId { get; set; }

    [StringLength(AsanaImport.MAX_GID_LENGTH)] public string? AsanaGid { get; set; }

    public ImportLoad? ImportLoad { get; set; }

    /// <summary>The projects that list the tag.</summary>
    public List<ProjectTag> Listings { get; set; } = new();

    /// <summary>The projects that have taken the tag off their list.</summary>
    public List<FormerProjectTag> FormerListings { get; set; } = new();

    /// <summary>The first of the colours that the fewest of <paramref name="taken" /> have.</summary>
    public static TagColour LeastUsedColour(IReadOnlyCollection<TagColour> taken) => LeastUsedColour(taken.GroupBy(colour => colour).ToDictionary(group => group.Key, group => group.Count()));

    /// <summary>The first of the colours that the fewest tags have, given how many tags have each colour.</summary>
    public static TagColour LeastUsedColour(IReadOnlyDictionary<TagColour, int> counts) => Enum.GetValues<TagColour>().MinBy(colour => counts.GetValueOrDefault(colour));
}
