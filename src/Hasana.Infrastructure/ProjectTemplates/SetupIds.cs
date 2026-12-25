using Hasana.Application.ProjectTemplates;

namespace Hasana.Infrastructure.ProjectTemplates;

/// <summary>What the project with <paramref name="FromId" /> has is called, by its ids, in the project with <paramref name="ToId" /> that is set up like it; either may be the one a project template will make.</summary>
internal sealed record SetupIds(long FromId, long ToId)
{
    /// <summary>The id of what did not come along.</summary>
    private const long GONE_ID = -1;

    public required IReadOnlyDictionary<long, long> Sections { get; init; }

    public required IReadOnlyDictionary<long, long> Fields { get; init; }

    public required IReadOnlyDictionary<long, long> Options { get; init; }

    /// <summary>What the Forms of the project are called, once they came along.</summary>
    public IReadOnlyDictionary<long, long> Forms { get; init; } = new Dictionary<long, long>();

    /// <summary>The ids of the Tags that came along.</summary>
    public required IReadOnlySet<long> TagIds { get; init; }

    /// <summary>The ids of the other projects that may be named; null for any.</summary>
    public IReadOnlySet<long>? ReadableProjectIds { get; init; }

    /// <summary>The ids of the Forms of other projects that may be named; null for any.</summary>
    public IReadOnlySet<long>? NameableFormIds { get; init; }

    /// <summary>The ids of the other projects a Rule may add tasks to or make them in; null for any.</summary>
    public IReadOnlySet<long>? RuleProjectIds { get; init; }

    /// <summary>Who fills each Template role that somebody does, by its id.</summary>
    public IReadOnlyDictionary<long, TemplateRoleFill> Fills { get; init; } = new Dictionary<long, TemplateRoleFill>();

    public long? SectionOf(long? id) => Find(Sections, id);

    public long? FieldOf(long? id) => Find(Fields, id);

    public long? OptionOf(long? id) => Find(Options, id);

    /// <summary>The id of the Form named by <paramref name="id" />; a Form that is gone, or that may be named and is of another project, keeps its own.</summary>
    public long FormOf(long id)
    {
        if (Forms.TryGetValue(id, out long kept))
            return kept;

        return NameableFormIds is null || NameableFormIds.Contains(id) ? id : GONE_ID;
    }

    /// <summary>The id of the project a Rule names by <paramref name="id" />; null for none.</summary>
    public long? RuleProjectOf(long? id) => ProjectOf(id, RuleProjectIds);

    /// <summary>The id of the project a condition names by <paramref name="id" />.</summary>
    public long ProjectOf(long id) => ProjectOf(id, ReadableProjectIds)!.Value;

    /// <summary>Who fills the Template role with <paramref name="roleId" />: nobody when both ids are null.</summary>
    public TemplateRoleFill FillOf(long roleId) => Fills.TryGetValue(roleId, out TemplateRoleFill fill) ? fill : new TemplateRoleFill(roleId);

    private long? ProjectOf(long? id, IReadOnlySet<long>? allowed)
    {
        if (id is not { } named)
            return null;

        if (named == FromId)
            return ToId;

        return allowed is null || allowed.Contains(named) ? named : GONE_ID;
    }

    private static long? Find(IReadOnlyDictionary<long, long> ids, long? id) => id is { } named ? ids.GetValueOrDefault(named, GONE_ID) : null;
}
