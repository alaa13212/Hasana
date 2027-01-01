using System.Reflection;
using Hasana.Application.Activity;
using Hasana.Application.MyWork;
using Hasana.Application.Reading;
using Hasana.Application.Tasks;
using Hasana.RemoteService;

namespace Hasana.Server.Client.Tests;

/// <summary>Which calls count as reads, after which what was read before may still be shown.</summary>
public sealed class ReadRoutesTests
{
    /// <summary>The calls named otherwise than Get or Has that only read. Add one here only when it changes nothing.</summary>
    private static readonly string[] OTHER_READS =
    [
        "DailyCheckService/FindMissingPermissions",
        "DependencyService/FindLinkable",
        "IntakeService/FindOriginals",
        "InviteService/List",
        "MentionService/Find",
        "MentionService/Suggest",
        "OrganisationSettingsService/CountFormsOpenToAnyone",
        "PaletteService/Find",
        "PersonService/List",
        "RelatedTaskService/FindRelatable",
        "ReportListService/Find",
        "RuleService/CountMatches",
        "RuleTrialService/FindRoute",
        "RuleTrialService/FindTasks",
        "RuleUseService/FindRulesAndFormsUsing",
        "SearchService/Name",
        "SearchService/Search",
        "SearchService/Suggest",
        "SlackTieService/FindUnrecognised",
        "TaskFilterService/CountValues",
        "TeamRemovalService/Check",
        "TeamService/CountTasksLeftBy",
    ];

    [Fact]
    public void A_call_not_named_Get_or_Has_counts_as_a_read_only_when_it_is_known_to_change_nothing() =>
        Assert.Equal(OTHER_READS, ReadsOf(method => !IsNamedAsRead(method)));

    [Fact]
    public void Every_call_that_counts_as_a_read_answers_something() =>
        Assert.Empty(ReadsOf(method => !method.ReturnType.IsGenericType));

    [Fact]
    public void Noting_a_visit_is_no_read_and_changes_what_no_read_answers()
    {
        string visit = RemoteRoutes.RouteOf(nameof(ITaskVisitService), nameof(ITaskVisitService.VisitAsync));

        Assert.Equal((false, true), (ReadRoutes.IsRead(visit), ReadRoutes.IsNote(visit)));
        Assert.False(ReadRoutes.IsNote(RemoteRoutes.RouteOf(nameof(ITaskService), nameof(ITaskService.SetStatusAsync))));
    }

    private static bool IsNamedAsRead(MethodInfo method) => method.Name.StartsWith("Get", StringComparison.Ordinal) || method.Name.StartsWith("Has", StringComparison.Ordinal);

    /// <summary>The routes that count as reads of the service methods that <paramref name="isMeant" /> picks, sorted.</summary>
    private static IReadOnlyList<string> ReadsOf(Func<MethodInfo, bool> isMeant) =>
        typeof(IMyWorkService).Assembly.GetTypes().Where(type => type.GetCustomAttribute<RemoteServiceAttribute>() is not null).SelectMany(type => type.GetMethods()).Where(isMeant)
            .Select(method => RemoteRoutes.RouteOf(method.DeclaringType!.Name, method.Name)).Where(ReadRoutes.IsRead).Order(StringComparer.Ordinal).ToList();
}
