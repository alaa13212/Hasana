using System.Net;
using System.Text;
using Hasana.Demo.Data;
using Hasana.Demo.Stores;
using Hasana.Domain.People;
using Hasana.Domain.Teams;

namespace Hasana.Demo.Site;

/// <summary>The HTML of the demo site's own pages.</summary>
internal static class DemoPages
{
    private const int INITIALS = 2;

    /// <summary>The text of the file <paramref name="name" /> built into the demo.</summary>
    public static string Resource(string name)
    {
        using Stream stream = typeof(AssemblyMarker).Assembly.GetManifestResourceStream($"Hasana.Demo.Site.{name}")!;
        using StreamReader reader = new(stream);
        return reader.ReadToEnd();
    }

    public static string Code(CodeQuestion question) => Page("Demo access",
        $"""
         <h1>Hasana demo</h1>
         <form method="post" action="{question.Action}" class="code">
           <label for="code">{Text(question.Words)}</label>
           <input id="code" name="code" type="password" autocomplete="current-password" required autofocus>
           <input name="to" type="hidden" value="{Text(question.To)}">
           {(question.IsWrong ? "<p class=\"error\" role=\"alert\">That code did not work. Check it and try again in a moment.</p>" : string.Empty)}
           <button class="primary">Continue</button>
         </form>
         """);

    public static string People(PeopleChoice choice)
    {
        StringBuilder teams = new();
        foreach (IGrouping<string, TeamMembership> team in choice.Memberships.OrderBy(membership => membership.Team.Id).GroupBy(membership => membership.Team.Name))
        {
            teams.Append($"<section><h2>{Text(team.Key)}</h2><div class=\"people\">");
            foreach (TeamMembership membership in team.OrderBy(membership => membership.Role).ThenBy(membership => membership.PersonId))
            {
                if (choice.People.FirstOrDefault(item => item.Id == membership.PersonId) is { } person)
                    teams.Append(Card(new PersonCard(person, TitleOf(choice, person), membership.Role.ToString())));
            }

            teams.Append("</div></section>");
        }

        HashSet<long> placed = choice.Memberships.Select(membership => membership.PersonId).ToHashSet();
        List<Person> others = choice.People.Where(person => !placed.Contains(person.Id)).ToList();
        if (others.Count > 0)
            teams.Append($"<section><h2>No team</h2><div class=\"people\">{string.Concat(others.Select(person => Card(new PersonCard(person, TitleOf(choice, person), string.Empty))))}</div></section>");

        return Page($"{choice.Organisation} · demo",
            $"""
             <h1>{Text(choice.Organisation)}</h1>
             <p class="intro">Choose a person to see Hasana as they do. Everything here is made up, and changes you make are shared with everyone trying the demo until it is reset.</p>
             <form method="post" action="{DemoSite.SIGN_IN_PATH}">
               <input name="to" type="hidden" value="{Text(choice.To)}">
               {teams}
             </form>
             {(choice.HasManage ? $"<footer><a href=\"{DemoSite.MANAGE_PATH}\">Back up or reset the demo</a></footer>" : string.Empty)}
             """);
    }

    /// <summary>The page that lists <paramref name="backups" />; <paramref name="isChosenGone" /> says that the one chosen before is no longer kept.</summary>
    public static string Manage(IReadOnlyList<string> backups, bool isChosenGone)
    {
        StringBuilder rows = new();
        foreach (string backup in backups)
            rows.Append($"<li><span>{Text(DemoKeeper.MadeAt(backup))} UTC</span>{Ask(new DemoAction(DemoActionKind.Restore, backup), "Restore")}</li>");

        return Page("Manage the demo",
            $"""
             <h1>Manage the demo</h1>
             <p class="intro">Each of these restarts the site. A backup or a restore takes less than a minute, a reset several. The site is backed up by itself before a reset or a restore, and the newest ten backups are kept.</p>
             {(isChosenGone ? "<p class=\"error\" role=\"alert\">That backup is no longer kept. Choose another.</p>" : string.Empty)}
             <div class="actions">{Ask(new DemoAction(DemoActionKind.Backup, string.Empty), "Back up now")}{Ask(new DemoAction(DemoActionKind.Reset, string.Empty), "Reset to fresh demo data")}</div>
             <h2>Backups</h2>
             {(backups.Count == 0 ? "<p>None yet.</p>" : $"<ul class=\"backups\">{rows}</ul>")}
             <footer><a href="{DemoSite.PATH}">Back to the people</a></footer>
             """);
    }

    /// <summary>The page that asks before <paramref name="action" /> replaces the site's data.</summary>
    public static string Confirm(DemoAction action)
    {
        (string title, string effect, string words) = action.Kind == DemoActionKind.Restore
            ? ("Restore the backup?", $"The demo goes back to the backup of {DemoKeeper.MadeAt(action.Name)} UTC. What people changed after it is taken away for everyone.", "Restore")
            : ("Reset the demo?", "The demo goes back to fresh demo data. What people changed is taken away for everyone.", "Reset");
        return Page(title,
            $"""
             <h1>{title}</h1>
             <p class="intro">{Text(effect)} The site is backed up first, and restarts.</p>
             <form method="post" action="{DemoSite.ACTION_PATH}" class="actions">
               <input type="hidden" name="name" value="{Text(action.Name)}">
               <input type="hidden" name="{DemoSite.SURE}" value="1">
               <button name="kind" value="{action.Kind}" class="primary">{words}</button>
               <a href="{DemoSite.MANAGE_PATH}" class="button">Cancel</a>
             </form>
             """);
    }

    public static string Working(DemoActionKind kind) => Page("Working",
        $"""
         <h1>{kind} started</h1>
         <p class="intro" data-wait="{DemoSite.MANAGE_PATH}">The site restarts to do it. This page goes on by itself once the site is back.</p>
         <script src="{DemoSite.SCRIPT_PATH}" defer></script>
         """);

    private static string TitleOf(PeopleChoice choice, Person person) =>
        choice.Data.People.FirstOrDefault(item => item.Email.Equals(person.Email, StringComparison.OrdinalIgnoreCase))?.Title ?? string.Empty;

    private static string Card(PersonCard card)
    {
        (Person person, string title, string role) = card;
        string initials = string.Concat(person.Name.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(INITIALS).Select(word => word[0]));
        string badge = person.IsWorkspaceAdmin ? "Admin" : role;
        return $"""
                <button name="person" value="{person.Id}" class="person">
                  <span class="avatar" style="--hue: {person.Id * 47 % 360}" aria-hidden="true">{Text(initials)}</span>
                  <span class="who"><strong dir="auto">{Text(person.Name)}</strong><span dir="auto">{Text(title)}</span></span>
                  <span class="badge {badge.ToLowerInvariant()}">{Text(badge)}</span>
                </button>
                """;
    }

    private static string Ask(DemoAction action, string words) =>
        $"<form method=\"post\" action=\"{DemoSite.ACTION_PATH}\"><input type=\"hidden\" name=\"name\" value=\"{Text(action.Name)}\"><button name=\"kind\" value=\"{action.Kind}\">{Text(words)}</button></form>";

    private static string Page(string title, string body) =>
        $"""
         <!doctype html>
         <html lang="en">
         <head>
           <meta charset="utf-8">
           <meta name="viewport" content="width=device-width, initial-scale=1">
           <title>{Text(title)}</title>
           <link rel="icon" href="/icon-192.png">
           <link rel="stylesheet" href="{DemoSite.STYLE_PATH}">
         </head>
         <body><main>{body}</main></body>
         </html>
         """;

    private static string Text(string text) => WebUtility.HtmlEncode(text);

    private readonly record struct PersonCard(Person Person, string Title, string Role);
}

/// <summary>What the page that asks for a code shows and where it sends the answer.</summary>
internal sealed record CodeQuestion(string Action, string Words, string To, bool IsWrong);

/// <summary>What the page that offers the people shows.</summary>
internal sealed record PeopleChoice(string Organisation, IReadOnlyList<Person> People, IReadOnlyList<TeamMembership> Memberships, DemoData Data, string To)
{
    public bool HasManage { get; init; }
}
