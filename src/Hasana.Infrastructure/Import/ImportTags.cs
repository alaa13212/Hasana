using System.Text.Json.Nodes;
using Hasana.Domain.Import;
using Hasana.Domain.Names;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Import;

internal sealed class ImportTags(HasanaDbContext db, IImportedWork imported, IRawCrawl crawl) : IImportTags
{
    private readonly Dictionary<string, long> _tagIds = new();

    private readonly HashSet<(long ProjectId, long TagId)> _listed = new();

    private IReadOnlyDictionary<string, JsonObject>? _definitions;

    public IReadOnlyDictionary<string, long> TagIds => _tagIds;

    public async Task EnsureAsync(long loadId, IReadOnlyList<TaskNode> nodes, CancellationToken cancellationToken)
    {
        Dictionary<string, string?> wanted = TagsOf(nodes).Where(tag => tag.GidOf() is { } gid && !_tagIds.ContainsKey(gid)).DistinctBy(tag => tag.GidOf()).ToDictionary(tag => tag.GidOf()!, tag => tag["name"].AsText());
        if (wanted.Count == 0)
            return;

        _definitions ??= await crawl.ReadDefinitionsAsync(RawItemKind.Tags, cancellationToken);
        Dictionary<string, string> names = wanted.ToDictionary(tag => tag.Key, tag => (_definitions.GetValueOrDefault(tag.Key)?["name"].AsText() ?? tag.Value).AsPlainName(DisplayName.MAX_LENGTH));
        string[] lowered = names.Values.Where(name => name.Length > 0).Select(name => name.ToLowerInvariant()).Distinct().ToArray();
        string[] gids = wanted.Keys.ToArray();
        List<Tag> known = await db.Tags.AsNoTracking().Where(tag => (tag.AsanaGid != null && gids.Contains(tag.AsanaGid)) || lowered.Contains(tag.Name.ToLower())).ToListAsync(cancellationToken);
        Dictionary<TagColour, int> colours = await db.Tags.GroupBy(tag => tag.Colour).Select(group => new { group.Key, Count = group.Count() }).ToDictionaryAsync(group => group.Key, group => group.Count, cancellationToken);
        List<Tag> made = new();
        List<(string Gid, Tag Tag)> matched = new();
        foreach ((string gid, string name) in names.Where(tag => tag.Value.Length > 0))
        {
            Tag tag = known.Concat(made).FirstOrDefault(candidate => candidate.AsanaGid == gid || candidate.Name.IsSameName(name))
                      ?? NewTag(new TagFacts(gid, name, _definitions.GetValueOrDefault(gid)?["color"].AsText(), loadId), colours);
            if (tag.Id == 0 && !made.Contains(tag))
                made.Add(tag);

            matched.Add((gid, tag));
        }

        if (made.Count > 0)
            await imported.AddAsync(new ImportAddition(loadId, made), cancellationToken);

        foreach ((string gid, Tag tag) in matched)
            _tagIds[gid] = tag.Id;
    }

    public IEnumerable<ProjectTag> ListIn(long projectId, IReadOnlyList<TaskNode> nodes) =>
        TagsOf(nodes).Select(tag => tag.GidOf()).OfType<string>().Where(_tagIds.ContainsKey).Select(gid => _tagIds[gid]).Distinct()
            .Where(tagId => _listed.Add((projectId, tagId))).Select(tagId => new ProjectTag { ProjectId = projectId, TagId = tagId });

    private static IEnumerable<JsonObject> TagsOf(IReadOnlyList<TaskNode> nodes) => nodes.SelectMany(node => node.WithDescendants()).SelectMany(node => node.Tags);

    private static Tag NewTag(TagFacts facts, Dictionary<TagColour, int> colours)
    {
        TagColour colour = AsanaTagColours.Nearest(facts.Colour) ?? Tag.LeastUsedColour(colours);
        colours[colour] = colours.GetValueOrDefault(colour) + 1;
        return new Tag { Name = facts.Name, Colour = colour, ImportLoadId = facts.LoadId, AsanaGid = facts.Gid };
    }

    private sealed record TagFacts(string Gid, string Name, string? Colour, long LoadId);
}
