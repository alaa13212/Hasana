using Hasana.Demo.Data;
using Hasana.Domain.Teams;

namespace Hasana.Demo.Seeding;

/// <summary>The scenes of a demo being written, and the ids of what the played ones made.</summary>
internal sealed class DemoScript(DemoData data, DemoDays days)
{
    private readonly List<DemoScene> _scenes = new();
    private readonly Dictionary<(string Kind, string Key), long> _ids = new();

    public DemoData Data { get; } = data;

    public DemoDays Days { get; } = days;

    /// <summary>When each project, task and portfolio is ready for others to use, by its key.</summary>
    public Dictionary<string, DateTimeOffset> ReadyAt { get; } = new();

    /// <summary>The scenes in the order they happened.</summary>
    public IReadOnlyList<DemoScene> Scenes => _scenes.OrderBy(scene => scene.At).ThenBy(scene => scene.Order).ToList();

    /// <summary>Adds what the person of <paramref name="deed" /> did at <paramref name="at" />; nobody signed in did it when that is null.</summary>
    public void Add(DateTimeOffset at, DemoDeed deed) =>
        _scenes.Add(new DemoScene(at, _scenes.Count, () => deed.Person is null ? null : IdOf(DemoKind.PERSON, deed.Person), $"{deed.What} (as {deed.Person ?? "nobody"}, day {(at - Days.Now).Days})", deed.Act));

    /// <summary>The id of the thing of <paramref name="kind" /> the file calls <paramref name="key" />.</summary>
    public long IdOf(string kind, string key) =>
        _ids.TryGetValue((kind, key), out long id) ? id : throw new InvalidOperationException($"The demo data names the {kind} \"{key}\", which is not there yet.");

    public IReadOnlyList<long> IdsOf(string kind, IEnumerable<string> keys) => keys.Select(key => IdOf(kind, key)).ToList();

    public void Keep((string Kind, string Key) name, long id) => _ids[name] = id;

    public DemoTeam TeamOf(string key) => Data.Teams.FirstOrDefault(team => team.Key == key) ?? throw new InvalidOperationException($"The demo data names the team \"{key}\", which it does not have.");

    /// <summary>The team a task for <paramref name="person" /> goes to: <paramref name="preferred" /> when they are in it, else their first.</summary>
    public DemoTeam TeamFor(string person, string preferred)
    {
        List<DemoTeam> teams = Data.Teams.Where(team => team.Members.Any(member => member.Person == person && member.Role != TeamRole.Guest)).ToList();
        return teams.Find(team => team.Key == preferred) ?? teams.FirstOrDefault() ?? throw new InvalidOperationException($"The demo data puts \"{person}\" in no team.");
    }

    /// <summary>Whether <paramref name="person" /> may assign the members of <paramref name="team" /> themselves.</summary>
    public bool CanAssign(string person, DemoTeam team) =>
        (!team.IsLeadOnly && team.Members.Any(member => member.Person == person && member.Role != TeamRole.Guest)) || CanDispatch(person, team);

    /// <summary>Whether <paramref name="person" /> leads or dispatches <paramref name="team" /> or a team above it.</summary>
    public bool CanDispatch(string person, DemoTeam team)
    {
        for (DemoTeam? at = team; at is not null; at = at.Parent is null ? null : TeamOf(at.Parent))
        {
            if (at.Members.Any(member => member.Person == person && member.Role is TeamRole.Lead or TeamRole.Dispatcher))
                return true;
        }

        return false;
    }

    /// <summary>The lead of <paramref name="team" />, else of the nearest team above with one.</summary>
    public string LeadOf(DemoTeam team) => PersonOver(team, role => role == TeamRole.Lead);

    /// <summary>Who triages the Intake of <paramref name="team" />: its Dispatcher, else its lead, else those above.</summary>
    public string TriagerOf(DemoTeam team) => PersonOver(team, role => role is TeamRole.Lead or TeamRole.Dispatcher);

    private string PersonOver(DemoTeam team, Func<TeamRole, bool> isWanted)
    {
        for (DemoTeam? at = team; at is not null; at = at.Parent is null ? null : TeamOf(at.Parent))
        {
            if (at.Members.Where(member => isWanted(member.Role)).MaxBy(member => member.Role) is { } found)
                return found.Person;
        }

        throw new InvalidOperationException($"The demo data gives the team \"{team.Key}\" no lead.");
    }
}

/// <summary>Something a person of the demo did.</summary>
internal sealed record DemoDeed(string? Person, string What, Func<IServiceProvider, Task> Act);

/// <summary>The kinds of things the demo data names by keys.</summary>
internal static class DemoKind
{
    public const string PERSON = "person";
    public const string TEAM = "team";
    public const string PROJECT = "project";
    public const string SECTION = "section";
    public const string TAG = "tag";
    public const string FORM = "form";
    public const string TASK = "task";
    public const string PORTFOLIO = "portfolio";
    public const string GOAL = "goal";
}
