using System.Text;
using Hasana.Application.Activity;
using Hasana.Application.Agents;
using Hasana.Application.Forms;
using Hasana.Application.Refusals;
using Hasana.Application.Settings;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Domain.Activity;
using Hasana.Domain.Agents;
using Hasana.Domain.Attachments;
using Hasana.Domain.Forms;
using Hasana.Domain.People;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Server.Apis.Tests.Extensions;
using Microsoft.EntityFrameworkCore;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace Hasana.Server.Apis.Tests;

/// <summary>The tools by which an agent of Omar, who is in no team, or of Huda, who leads the Store team, reads and sends the Forms of Art.</summary>
public sealed class AgentFormToolTests(PostgresContainer postgres) : FormTestsBase(postgres)
{
    private readonly List<McpClient> _agents = [];

    public override async ValueTask DisposeAsync()
    {
        foreach (McpClient agent in _agents)
            await agent.DisposeAsync();

        await base.DisposeAsync();
    }

    [Fact]
    public async Task A_Read_only_agent_lists_the_open_forms_of_a_project_a_team_or_everyone_as_its_person_may_see_them()
    {
        long hidden = await Cast.Mona.CreateProjectAsync("Secret launch", (Cast.ArtId, ItemVisibility.Private));
        long offered = await Forms.OfferAsync("Offered request", hidden);
        long inside = await Forms.OpenAsync(content => content.Name = "Inside request");
        long closed = await Forms.OfferAsync("Closed request");
        await Forms.SetAudienceAsync(closed, FormAudience.Nobody);
        McpClient omar = await OpenAsync(Cast.Omar, AgentAccess.ReadOnly);
        McpClient mona = await OpenAsync(Cast.Mona, AgentAccess.ReadOnly);

        Assert.Equal([new AgentForm(offered, "Offered request", "Art")], await ListAsync(omar, new { }));
        Assert.Equal([offered], (await ListAsync(omar, new { teamId = Cast.ArtId })).Select(form => form.Id));
        Assert.Empty(await ListAsync(omar, new { teamId = Cast.StudioId }));
        Assert.Equal([new AgentForm(inside, "Inside request", "Art")], await ListAsync(omar, new { projectId = Cast.ProjectId }));
        Assert.Empty(await ListAsync(omar, new { projectId = Cast.ProjectId, teamId = Cast.ArtId }));
        Assert.Equal([offered], (await ListAsync(mona, new { projectId = hidden, teamId = Cast.ArtId })).Select(form => form.Id));
        await omar.AssertRefusedAsync(Refusal.UnknownProject, ("list_forms", McpClientCalls.Args(new { projectId = hidden })));
    }

    [Fact]
    public async Task A_form_is_read_with_its_questions_by_its_id_or_link_and_a_hidden_or_closed_one_is_refused()
    {
        long hidden = await Cast.Mona.CreateProjectAsync("Secret launch", (Cast.ArtId, ItemVisibility.Private));
        long form = await OpenAskingAsync();
        long secret = await Forms.OpenAsync(content => content.Name = "Secret request", hidden);
        long closed = await Forms.OpenAsync();
        await Forms.SetAudienceAsync(closed, FormAudience.Nobody);
        McpClient omar = await OpenAsync(Cast.Omar, AgentAccess.ReadOnly);

        AgentFormDetail read = await omar.ReadAsync<AgentFormDetail>("get_form", new { formId = form });
        AgentFormDetail byLink = await omar.ReadAsync<AgentFormDetail>("get_form", new { key = await Forms.KeyAsync(form) });

        Assert.Equal((form, await Forms.KeyAsync(form), "Banner request", "Tell us **all**", null), (read.Id, read.Key, read.Name, read.Introduction, read.HasMoreReaders));
        Assert.Equal((read.Id, read.Version), (byLink.Id, byLink.Version));
        Assert.Equal(["How many?", "Which size?", "Which paper?", "Any pictures?"], read.Questions.Skip(2).Select(question => question.Question));
        AgentFormQuestion number = QuestionOf(read, "How many?");
        Assert.Equal((FormQuestionKind.Number, true, (decimal?)1, (decimal?)10), (number.Kind, number.IsRequired, number.MinNumber, number.MaxNumber));
        AgentFormQuestion size = QuestionOf(read, "Which size?");
        Assert.Equal(["Small", "Large"], size.Options.Select(option => option.Name));
        Assert.Equal([size.Options[1].Id], QuestionOf(read, "Which paper?").ShownForOptionIds);
        await omar.AssertRefusedAsync(Refusal.UnknownForm, ("get_form", McpClientCalls.Args(new { formId = secret })));
        await omar.AssertRefusedAsync(Refusal.UnknownForm, ("get_form", McpClientCalls.Args(new { })));
        await omar.AssertRefusedAsync(Refusal.FormClosed, ("get_form", McpClientCalls.Args(new { formId = closed })));
        Assert.True((await CallAsync(omar, new { key = read.Key, version = read.Version })).IsError);
        Assert.Equal(0, await CountTasksAsync());
    }

    [Fact]
    public async Task A_sent_form_makes_a_task_its_person_asked_for_with_the_answers_files_and_links_marked_as_the_agents()
    {
        long id = await OpenAskingAsync();
        McpClient omar = await OpenAsync(Cast.Omar);
        AgentFormDetail form = await omar.ReadAsync<AgentFormDetail>("get_form", new { formId = id });

        SentForm sent = await omar.ReadAsync<SentForm>("send_form", new
        {
            form = SendingOf(form,
                new { questionId = QuestionOf(form, "How many?").Id, number = 3 },
                new { questionId = QuestionOf(form, "Which size?").Id, optionIds = new[] { QuestionOf(form, "Which size?").Options[0].Id } },
                new { questionId = QuestionOf(form, "Any pictures?").Id, files = new[] { FileOf("hero.txt", "clean") }, links = new[] { new { url = "https://example.com/brief", name = "The brief" } } }),
        });

        Assert.Equal("Thank you.", sent.AfterSending);
        TaskDetail task = await Cast.Dina.Tasks.GetTaskAsync(sent.TaskId, Ct);
        Assert.Equal(("A mural", "Art", "Omar Haddad"), (task.Name, task.AssigneeTeam?.Name, task.Requester?.Name));
        Assert.Contains("**How many?**\n\n3", task.Description);
        Assert.Equal(["hero.txt", "The brief"], task.Attachments!.Select(file => file.Name).Order());
        Assert.Equal(ScanState.Scanning, task.Attachments!.Single(file => file.Name == "hero.txt").Scan);
        ActivityView made = Assert.Single(await HistoryAsync(Cast.Dina, sent.TaskId), entry => entry.Kind == ActivityKind.CreatedThroughForm);
        Assert.Equal((ActorKind.Agent, (long?)Cast.Omar.Id), (made.Actor.Kind, made.Actor.Id));
    }

    [Fact]
    public async Task Wrong_and_missing_answers_are_refused_by_question_and_nothing_is_made_or_kept()
    {
        long id = await OpenAskingAsync();
        McpClient omar = await OpenAsync(Cast.Omar);
        AgentFormDetail form = await omar.ReadAsync<AgentFormDetail>("get_form", new { formId = id });
        long pictures = QuestionOf(form, "Any pictures?").Id;
        object picture = new { questionId = pictures, files = new[] { FileOf("hero.txt", "clean") } };

        string missing = await RefusedAsync(omar, SendingOf(form, picture));
        string wrong = await RefusedAsync(omar, SendingOf(form, picture, new { questionId = QuestionOf(form, "How many?").Id, number = 11 },
            new { questionId = QuestionOf(form, "Which size?").Id, optionIds = new[] { QuestionOf(form, "Which paper?").Options[0].Id } }));

        Assert.Contains($"{QuestionOf(form, "How many?").Id} \"How many?\": MissingAnswer", missing);
        Assert.Contains("Nothing was sent.", missing);
        Assert.Contains("\"How many?\": ", wrong);
        Assert.Contains("\"Which size?\": ", wrong);
        Assert.StartsWith("Refused: FormChanged.", await RefusedAsync(omar, SendingOf(form with { Version = form.Version - 1 }, picture)));
        await AssertNothingKeptAsync();
    }

    [Fact]
    public async Task An_answer_to_a_question_that_is_hidden_does_not_count()
    {
        long id = await OpenAskingAsync();
        McpClient omar = await OpenAsync(Cast.Omar);
        AgentFormDetail form = await omar.ReadAsync<AgentFormDetail>("get_form", new { formId = id });
        AgentFormQuestion size = QuestionOf(form, "Which size?");
        AgentFormQuestion paper = QuestionOf(form, "Which paper?");
        object many = new { questionId = QuestionOf(form, "How many?").Id, number = 3 };

        string asked = await RefusedAsync(omar, SendingOf(form, many, new { questionId = size.Id, optionIds = new[] { size.Options[1].Id } }));
        SentForm sent = await omar.ReadAsync<SentForm>("send_form", new
        {
            form = SendingOf(form, many, new { questionId = size.Id, optionIds = new[] { size.Options[0].Id } }, new { questionId = paper.Id, optionIds = new[] { paper.Options[0].Id } }),
        });

        Assert.Contains("\"Which paper?\": MissingAnswer", asked);
        Assert.DoesNotContain("Which paper?", (await Cast.Dina.Tasks.GetTaskAsync(sent.TaskId, Ct)).Description);
    }

    [Fact]
    public async Task A_file_over_the_size_limit_is_refused_and_nothing_is_made()
    {
        long id = await OpenAskingAsync();
        IOrganisationSettingsService settings = Cast.Workspace.Server.Api<IOrganisationSettingsService>(Cast.Workspace.Admin.Browser);
        OrganisationSettingsForm changed = (await settings.GetAsync(Ct)).ToForm();
        changed.AttachmentSizeLimitMegabytes = 1;
        await settings.ChangeAsync(changed, Ct);
        McpClient omar = await OpenAsync(Cast.Omar);
        AgentFormDetail form = await omar.ReadAsync<AgentFormDetail>("get_form", new { formId = id });

        string refused = await RefusedAsync(omar, SendingOf(form, new { questionId = QuestionOf(form, "How many?").Id, number = 3 },
            new { questionId = QuestionOf(form, "Any pictures?").Id, files = new[] { FileOf("small.txt", "clean"), FileOf("big.txt", new string('a', 1024 * 1024 + 1)) } }));

        Assert.StartsWith("Refused: AttachmentTooLarge.", refused);
        await AssertNothingKeptAsync();
    }

    [Fact]
    public async Task The_files_of_two_answers_are_all_attached_and_a_sending_that_fails_leaves_none()
    {
        long id = await Forms.OpenAsync(content =>
        {
            content.Questions.Add(FormCast.Question(FormQuestionKind.Files, "Any pictures?"));
            content.Questions.Add(FormCast.Question(FormQuestionKind.Files, "Any texts?"));
        });
        McpClient omar = await OpenAsync(Cast.Omar);
        AgentFormDetail form = await omar.ReadAsync<AgentFormDetail>("get_form", new { formId = id });
        object sending = SendingOf(form,
            new { questionId = QuestionOf(form, "Any pictures?").Id, files = new[] { FileOf("one.txt", "clean"), FileOf("two.txt", "clean") } },
            new { questionId = QuestionOf(form, "Any texts?").Id, files = new[] { FileOf("three.txt", "clean") } });

        SentForm sent = await omar.ReadAsync<SentForm>("send_form", new { form = sending });
        FailingCommits commits = new("INSERT INTO tasks");
        Cast.Workspace.Server.Intercept(commits);
        CallToolResult failed = await CallAsync(omar, sending);

        Assert.Equal((true, 1), (failed.IsError, commits.Count));
        Assert.Equal(3, Cast.Workspace.Server.Files.Keys.Count);
        TaskDetail made = await Cast.Dina.Tasks.GetTaskAsync(sent.TaskId, Ct);
        Assert.Equal(["one.txt", "two.txt", "three.txt"], made.Attachments!.Select(attachment => attachment.Name));
    }

    [Fact]
    public async Task A_form_sent_too_often_is_refused_before_its_files_are_stored()
    {
        long id = await OpenAskingAsync();
        await using (HasanaDbContext db = Cast.Workspace.OpenDatabase())
        {
            db.CountedSendings.AddRange(Enumerable.Range(0, CountedSending.MAX_PER_PERSON)
                .Select(_ => new CountedSending { FormId = id, PersonId = Cast.Omar.Id, At = Cast.Workspace.Server.Clock.GetUtcNow() }));
            await db.SaveChangesAsync(Ct);
        }

        McpClient omar = await OpenAsync(Cast.Omar);
        AgentFormDetail form = await omar.ReadAsync<AgentFormDetail>("get_form", new { formId = id });

        string refused = await RefusedAsync(omar, SendingOf(form, new { questionId = QuestionOf(form, "How many?").Id, number = 3 },
            new { questionId = QuestionOf(form, "Any pictures?").Id, files = new[] { FileOf("hero.txt", "clean") } }));

        Assert.StartsWith("Refused: FormSentTooOften.", refused);
        await AssertNothingKeptAsync();
    }

    [Fact]
    public async Task An_agent_held_for_a_form_sends_one_of_those_named_and_the_task_is_assigned()
    {
        (TestWorkspace.Member huda, long task) = await AddStoreTaskAsync();
        long id = await Forms.OfferAsync("Banner request");
        await Cast.Sami.Teams.ChangePoliciesAsync(new TeamPoliciesForm { TeamId = Cast.ArtId, IsFormRequired = true, DispatcherIds = null }, Ct);
        McpClient agent = await OpenAsync(huda);

        string held = McpClientCalls.TextOf(await agent.CallToolAsync("create_task", McpClientCalls.Args(new { task = new { projectId = await ProjectOfAsync(task), name = "Sign", requestToTeamId = Cast.ArtId } }), cancellationToken: Ct));
        Assert.StartsWith("Refused: FormRequired.", held);
        Assert.Contains($"{id} \"Banner request\": http", held);
        AgentFormDetail form = await agent.ReadAsync<AgentFormDetail>("get_form", new { formId = id, taskId = task });
        SentForm sent = await agent.ReadAsync<SentForm>("send_form", new { form = new { key = form.Key, version = form.Version, taskId = task } });

        Assert.Equal((task, false), (sent.TaskId, form.HasMoreReaders));
        Assert.DoesNotContain(form.Questions, question => question.Question == "Name" || question.Kind == FormQuestionKind.ShortText);
        TaskDetail detail = await huda.Tasks.GetTaskAsync(task, Ct);
        Assert.Equal(("Art", "Huda Karim"), (detail.AssigneeTeam?.Name, detail.Requester?.Name));
        Assert.Equal(ActorKind.Agent, Assert.Single(await HistoryAsync(huda, task), entry => entry.Kind == ActivityKind.FormFilledIn).Actor.Kind);
    }

    [Fact]
    public async Task A_private_task_waits_for_the_persons_word_before_more_people_read_it()
    {
        (TestWorkspace.Member huda, long storeId) = await AddStoreAsync();
        long secret = await huda.CreateProjectAsync("Secret sale", (storeId, ItemVisibility.Private));
        long task = await huda.QuickAddAsync(secret, "Name the sale");
        long id = await Forms.OfferAsync("Banner request");
        McpClient agent = await OpenAsync(huda);
        AgentFormDetail form = await agent.ReadAsync<AgentFormDetail>("get_form", new { formId = id, taskId = task });

        string warned = await RefusedAsync(agent, new { key = form.Key, version = form.Version, taskId = task });

        Assert.True(form.HasMoreReaders);
        Assert.Equal("Refused: MoreReadersNotConfirmed. Nothing was changed. Warning: this lists a private task where more people can read it or its subtasks. Ask your person, and call again with hasConfirmedReaders true only if they agree.", warned);
        Assert.Null((await huda.Tasks.GetTaskAsync(task, Ct)).AssigneeTeam);
        await agent.CallOkAsync("send_form", new { form = new { key = form.Key, version = form.Version, taskId = task, hasConfirmedReaders = true } });
        Assert.Equal("Art", (await huda.Tasks.GetTaskAsync(task, Ct)).AssigneeTeam?.Name);
    }

    [Fact]
    public async Task More_readers_are_asked_about_last_so_no_word_is_asked_for_what_is_refused_anyway()
    {
        (TestWorkspace.Member huda, long storeId) = await AddStoreAsync();
        long secret = await huda.CreateProjectAsync("Secret sale", (storeId, ItemVisibility.Private));
        long milestone = await huda.QuickAddAsync(secret, "Sale opens");
        await huda.Tasks.SetMilestoneAsync(new MilestoneForm { TaskId = milestone, IsMilestone = true }, Ct);
        long held = await huda.QuickAddAsync(secret, "Name the sale");
        await huda.AssignAsync(held, huda.Id);
        long free = await huda.QuickAddAsync(secret, "Pick a colour");
        long id = await Forms.OfferAsync("Banner request");
        await Forms.ChangeAsync(id, content => content.Questions.Add(FormCast.RequiredQuestion(FormQuestionKind.Number, "How many?")));
        McpClient agent = await OpenAsync(huda);

        Assert.StartsWith("Refused: MilestoneNotForIntake.", await SendOnAsync(milestone));
        Assert.StartsWith("Refused: AgentHandOffNotAllowed.", await SendOnAsync(held));
        Assert.Contains("\"How many?\": MissingAnswer", await SendOnAsync(free));
        return;

        async Task<string> SendOnAsync(long task)
        {
            AgentFormDetail form = await agent.ReadAsync<AgentFormDetail>("get_form", new { formId = id, taskId = task });
            Assert.True(form.HasMoreReaders);
            return await RefusedAsync(agent, new { key = form.Key, version = form.Version, taskId = task });
        }
    }

    [Fact]
    public async Task A_form_hands_no_task_of_another_team_over_for_an_agent_though_its_person_may()
    {
        (TestWorkspace.Member huda, long task) = await AddStoreTaskAsync();
        long id = await Forms.OfferAsync("Banner request");
        await huda.AssignAsync(task, huda.Id);
        McpClient agent = await OpenAsync(huda);
        AgentFormDetail form = await agent.ReadAsync<AgentFormDetail>("get_form", new { formId = id, taskId = task });

        await agent.AssertRefusedAsync(Refusal.AgentHandOffNotAllowed, ("send_form", McpClientCalls.Args(new { form = new { key = form.Key, version = form.Version, taskId = task } })));

        Assert.Equal("Store", (await huda.Tasks.GetTaskAsync(task, Ct)).AssigneeTeam?.Name);
        await Forms.FillInAsync((huda, id, task));
        Assert.Equal("Art", (await huda.Tasks.GetTaskAsync(task, Ct)).AssigneeTeam?.Name);
    }

    [Fact]
    public async Task A_Public_form_sent_by_an_agent_is_its_persons_and_no_Outside_request()
    {
        IOrganisationSettingsService settings = Cast.Workspace.Server.Api<IOrganisationSettingsService>(Cast.Workspace.Admin.Browser);
        OrganisationSettingsForm changed = (await settings.GetAsync(Ct)).ToForm();
        changed.CanOpenFormsToAnyone = true;
        await settings.ChangeAsync(changed, Ct);
        long id = await Forms.OpenAsync();
        await Forms.SetAudienceAsync(id, FormAudience.Anyone);
        McpClient omar = await OpenAsync(Cast.Omar);
        AgentFormDetail form = await omar.ReadAsync<AgentFormDetail>("get_form", new { formId = id });

        SentForm sent = await omar.ReadAsync<SentForm>("send_form", new { form = SendingOf(form) });

        Assert.Equal("Omar Haddad", (await Cast.Dina.Tasks.GetTaskAsync(sent.TaskId, Ct)).Requester?.Name);
        Assert.DoesNotContain(await HistoryAsync(Cast.Dina, sent.TaskId), entry => entry.Actor.Kind == ActorKind.Outside);
    }

    [Fact]
    public async Task The_tools_about_forms_are_these_three()
    {
        McpClient omar = await OpenAsync(Cast.Omar);

        Assert.Equal(["get_form", "list_forms", "send_form"], (await omar.ListToolsAsync(cancellationToken: Ct)).Select(tool => tool.Name).Where(name => name.Contains("form", StringComparison.Ordinal)).Order());
    }

    private protected override Task<ArtTeamCast> StartCastAsync() => ArtTeamCast.StartWithScannerAsync(Postgres);

    private static AgentFormQuestion QuestionOf(AgentFormDetail form, string question) => form.Questions.Single(asked => asked.Question == question);

    private static object FileOf(string name, string content) => new { name, contentBase64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(content)) };

    /// <summary>The answers to send, the first question, for the task's name, answered "A mural".</summary>
    private static object SendingOf(AgentFormDetail form, params object[] answers) =>
        new { key = form.Key, version = form.Version, answers = answers.Prepend(new { questionId = form.Questions[0].Id, text = "A mural" }) };

    private static Task<CallToolResult> CallAsync(McpClient agent, object sending) => agent.CallToolAsync("send_form", McpClientCalls.Args(new { form = sending }), cancellationToken: Ct).AsTask();

    /// <summary>What the agent is told when its sending is refused.</summary>
    private static async Task<string> RefusedAsync(McpClient agent, object sending)
    {
        CallToolResult result = await CallAsync(agent, sending);
        Assert.True(result.IsError);
        return McpClientCalls.TextOf(result);
    }

    private static async Task<IReadOnlyList<AgentForm>> ListAsync(McpClient agent, object arguments) => (await agent.ReadAsync<AgentPage<AgentForm>>("list_forms", arguments)).Items;

    private async Task<McpClient> OpenAsync(TestWorkspace.Member member, AgentAccess access = AgentAccess.ReadAndChange)
    {
        McpClient agent = await Cast.Workspace.Server.Agents.OpenMcpAsync((await Cast.Workspace.Server.Agents.ConnectAsync(member.Browser, access)).AccessToken);
        _agents.Add(agent);
        return agent;
    }

    /// <summary>An open Form that needs a number from 1 to 10, asks for a size and, for a large one, needs a paper, and takes files.</summary>
    private Task<long> OpenAskingAsync() => Forms.OpenAsync(content =>
    {
        (content.Introduction, content.AfterSending) = ("Tell us **all**", "Thank you.");
        FormQuestionForm number = FormCast.RequiredQuestion(FormQuestionKind.Number, "How many?");
        (number.MinNumber, number.MaxNumber) = (1, 10);
        FormQuestionForm size = FormCast.Choice((FormQuestionKind.SingleChoice, "Which size?"), "Small", "Large");
        FormQuestionForm paper = FormCast.ShownFor(FormCast.Choice((FormQuestionKind.SingleChoice, "Which paper?"), "Matt", "Gloss"), (size, [1]));
        paper.IsRequired = true;
        FormQuestionForm files = FormCast.Question(FormQuestionKind.Files, "Any pictures?");
        files.Fills = FormAnswerPlace.Attachments;
        content.Questions.AddRange([number, size, paper, files]);
    });

    private async Task<(TestWorkspace.Member Huda, long StoreId)> AddStoreAsync()
    {
        long store = await Cast.Workspace.CreateTeamAsync("Store");
        return (await Cast.Workspace.AddPersonToAsync("Huda Karim", (store, TeamRole.Lead)), store);
    }

    private async Task<(TestWorkspace.Member Huda, long Task)> AddStoreTaskAsync()
    {
        (TestWorkspace.Member huda, long store) = await AddStoreAsync();
        return (huda, await huda.QuickAddAsync(await huda.CreateProjectAsync("Shop", store), "Poster for the window"));
    }

    private Task<IReadOnlyList<ActivityView>> HistoryAsync(TestWorkspace.Member reader, long task) => Cast.Workspace.Server.Api<ITaskActivityService>(reader.Browser).GetActivityAsync(task, Ct);

    private async Task<long> ProjectOfAsync(long task)
    {
        await using HasanaDbContext db = Cast.Workspace.OpenDatabase();
        return await db.TaskHomes.Where(home => home.TaskId == task).Select(home => home.ProjectId).SingleAsync(Ct);
    }

    private async Task<int> CountTasksAsync()
    {
        await using HasanaDbContext db = Cast.Workspace.OpenDatabase();
        return await db.Tasks.CountAsync(Ct);
    }

    /// <summary>Fails if a task or an upload is there.</summary>
    private async Task AssertNothingKeptAsync()
    {
        await using HasanaDbContext db = Cast.Workspace.OpenDatabase();
        Assert.Equal((0, 0), (await db.Tasks.CountAsync(Ct), await db.Attachments.CountAsync(Ct)));
    }
}
