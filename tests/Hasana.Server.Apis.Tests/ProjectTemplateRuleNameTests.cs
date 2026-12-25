using Hasana.Application.Deletion;
using Hasana.Application.ProjectTemplates;
using Hasana.Application.Rules;
using Hasana.Domain.Visibility;

namespace Hasana.Server.Apis.Tests;

/// <summary>What the names of a template's Rules say of the projects the Rules name.</summary>
public sealed class ProjectTemplateRuleNameTests(PostgresContainer postgres) : ProjectTemplatePartsTestsBase(postgres)
{
    private const string SECRET = "Secret merger";

    [Theory]
    [InlineData("When a task is added → Add the task to the project “Secret merger”", "When a task is added → Add the task to a project")]
    [InlineData("When a task is added → Add the task to “Talks” in the project “Secret merger”", "When a task is added → Add the task to a project")]
    [InlineData("عند إضافة مهمة ← إضافة المهمة إلى المشروع «Secret merger»", "عند إضافة مهمة ← إضافة المهمة إلى a project")]
    [InlineData("Copy to SECRET MERGER now", "Copy to a project now")]
    [InlineData("When a task is added → Add the task to the project “Secret mer…", "When a task is added → Add the task to a project…")]
    [InlineData("Add the comment “Tell everyone who works on the launch that the next talks are to be held  Secret”", "Add the comment “Tell everyone who works on the launch that the next talks are to be held  a project”")]
    [InlineData("When a task moves to “Secret” → Add the task to the project “Secret merger”", "When a task moves to “Secret” → Add the task to a project")]
    public async Task A_saved_project_and_a_saved_rule_leave_the_name_of_a_Private_project_out(string name, string kept)
    {
        (long hidden, long talks) = await AddSecretAsync(ItemVisibility.Private);
        await Rules.MakeAsync((name, RuleCast.Added), RuleCast.AddTo(hidden, talks));

        long savedId = await SaveAsTemplateAsync();
        await AddRuleAsync((name, RuleCast.Added), RuleCast.AddTo(hidden, talks));

        foreach (long templateId in new[] { savedId, Template.Id })
        {
            Assert.Equal(kept, await OnlyNameAsync(templateId));
            ProjectFromTemplate made = await UseAsync(Huda, new ProjectFromTemplateForm { TemplateId = templateId, Name = "Elsewhere", TeamId = AirId, OwnerId = Huda.Id });
            Assert.Equal([kept], made.RulesToFix);
            Assert.Equal(kept, Assert.Single((await Rules.Of(Huda).GetRulesAsync(made.ProjectId, Ct)).Rules).Name);
        }
    }

    [Fact]
    public async Task The_name_of_a_Public_project_stays()
    {
        (long shown, long talks) = await AddSecretAsync(ItemVisibility.Public);
        await Rules.MakeAsync(($"Copy to {SECRET}", RuleCast.Added), RuleCast.AddTo(shown, talks));

        Assert.Equal($"Copy to {SECRET}", await OnlyNameAsync(await SaveAsTemplateAsync()));
    }

    [Fact]
    public async Task Projects_named_by_a_new_task_a_comment_or_since_deleted_are_left_out_too()
    {
        (long hidden, _) = await AddSecretAsync(ItemVisibility.Private);
        await Rules.MakeAsync(($"Create in {SECRET}", RuleCast.Added), RuleCast.CreateIn(hidden, new RuleNewTaskForm { Name = "Next" }));
        await Rules.MakeAsync(($"Say {SECRET}", RuleCast.Added), RuleCast.Say($"See [x](hasana:project/{hidden})"));
        await Cast.Workspace.Server.Api<IDeletionService>(Cast.Lina.Browser).DeleteProjectAsync(hidden, Ct);

        IReadOnlyList<RuleView> rules = (await Parts(Cast.Omar).GetRulesAsync(await SaveAsTemplateAsync(), Ct)).Rules;

        Assert.Equal(["Create in a project", "Say a project"], rules.Select(rule => rule.Name));
    }

    private async Task<(long ProjectId, long TalksId)> AddSecretAsync(ItemVisibility visibility)
    {
        long id = await Cast.Mona.CreateProjectAsync(SECRET, (Cast.ArtId, visibility));
        return (id, await Rules.AddSectionAsync("Talks", id));
    }

    private Task<long> SaveAsTemplateAsync() =>
        Templates(Cast.Mona).SaveProjectAsTemplateAsync(new ProjectAsTemplateForm { ProjectId = Cast.ProjectId, Name = "Kept", TeamId = Cast.ArtId }, Ct);

    private async Task<string> OnlyNameAsync(long templateId) => Assert.Single((await Parts(Cast.Omar).GetRulesAsync(templateId, Ct)).Rules).Name;
}
