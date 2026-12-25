using Hasana.Application.Attachments;
using Hasana.Application.Deletion;
using Hasana.Application.Drafts;
using Hasana.Application.Forms;
using Hasana.Application.Refusals;
using Hasana.Domain.Drafts;
using Hasana.Domain.Forms;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;
using ModelContextProtocol.Client;

namespace Hasana.Server.Apis.Tests;

/// <summary>Drafts of Forms: answers kept for their sender alone until they are sent or thrown away.</summary>
public sealed class FormDraftTests(PostgresContainer postgres) : FormTestsBase(postgres)
{
    [Fact]
    public async Task Answers_come_back_in_another_browser_with_their_files_and_to_nobody_else()
    {
        long form = await Forms.OpenAsync(AskForMore);
        long file = await UploadAsync(form);
        FormFilling given = await FillAsync(form);
        given.Answers[2].Text = "For **families**.";
        given.Answers[3].Files = [new AnswerFile("hero.png", file), new AnswerFile("The brief", Url: "https://example.com/brief")];

        long version = await SaveAsync(form, given);

        TestWorkspace.Member elsewhere = Cast.Omar with { Browser = Cast.Workspace.Server.CreateSessionBrowser(Cast.Omar.Id) };
        FormDraftView draft = (await ReadAsync(elsewhere, form))!;
        FormFilling found = new(await Forms.ReadAsync(elsewhere, form), DateOnly.MinValue);
        found.Restore(draft.Answers);
        Assert.Equal((1, 1), (version, draft.Version));
        Assert.Equal(("A banner", "For **families**."), (found.Answers[0].Line, found.Answers[2].Text));
        Assert.Equal(given.Answers[3].Files, found.Answers[3].Files);
        Assert.Null(await ReadAsync(Cast.Dina, form));
        Assert.Empty(await ListAsync(Cast.Dina));
    }

    [Fact]
    public async Task There_is_one_draft_a_form_and_it_goes_once_nothing_is_answered()
    {
        long form = await Forms.OpenAsync(AskForMore);
        FormFilling filling = await FillAsync(form);
        long first = await SaveAsync(form, filling);
        filling.Answers[0].Line = "A poster";

        long second = await SaveAsync((form, first), filling);
        long same = await SaveAsync((form, second), filling);

        Assert.Equal((1, 2, 2), (first, second, same));
        Assert.Equal("A poster", Assert.Single(await ListAsync(Cast.Omar)).Excerpt);
        filling.Answers[0].Line = " ";
        Assert.Equal(0, await SaveAsync((form, second), filling));
        Assert.Null(await ReadAsync(Cast.Omar, form));
        filling.Answers[0].Line = "Again";
        await TestWorkspace.AssertRefusedAsync(Refusal.DraftGone, () => SaveAsync((form, second), filling));
    }

    [Fact]
    public async Task Drafts_are_listed_with_those_of_comments_even_of_a_form_in_a_project_the_sender_may_not_read()
    {
        long hidden = await Cast.Mona.CreateProjectAsync("Secret launch", (Cast.ArtId, ItemVisibility.Private));
        long form = await Forms.OpenAsync(projectId: hidden);
        long task = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Logo");
        await Cast.Workspace.Server.Api<IDraftService>(Cast.Omar.Browser).SaveDraftAsync(new SaveDraftForm { Place = DraftPlace.OfComment(task), Text = "Front and side" }, Ct);
        await SaveAsync(form, await FillAsync(form));

        IReadOnlyList<DraftSummary> listed = await ListAsync(Cast.Omar);

        Assert.Equal(["Banner request", "Logo"], listed.Select(draft => draft.ItemName).Order());
        DraftSummary answers = listed.Single(draft => draft.Form is not null);
        Assert.Equal((null, "A banner", true, await Forms.KeyAsync(form)), (answers.TaskId, answers.Excerpt, answers.Form!.IsOpen, answers.Form.Key));
    }

    [Fact]
    public async Task While_the_form_is_closed_the_draft_stays_and_is_sent_once_it_opens_again()
    {
        long form = await Forms.OpenAsync();
        FormFilling filling = await FillAsync(form);
        long version = await SaveAsync(form, filling);
        await Forms.SetAudienceAsync(form, FormAudience.Nobody);

        Assert.False(Assert.Single(await ListAsync(Cast.Omar)).Form!.IsOpen);
        Assert.False((await ReadAsync(Cast.Omar, form))!.Form.IsOpen);
        await TestWorkspace.AssertRefusedAsync(Refusal.FormClosed, () => Forms.Of(Cast.Omar).SendAsync(filling.ToSubmission(), Ct));
        filling.Answers[0].Line = "A poster";
        Assert.Equal(2, await SaveAsync((form, version), filling));
        await TestWorkspace.AssertRefusedAsync(Refusal.FormClosed, () => Drafts(Cast.Mona).SaveFormDraftAsync(DraftOf(filling, 0), Ct));

        await Forms.SetAudienceAsync(form, FormAudience.Organisation);
        await Forms.Of(Cast.Omar).SendAsync(filling.ToSubmission(), Ct);
        Assert.Empty(await ListAsync(Cast.Omar));
        await TestWorkspace.AssertRefusedAsync(Refusal.DraftGone, () => SaveAsync((form, 2), filling));
    }

    [Fact]
    public async Task A_draft_of_a_changed_form_keeps_the_answers_whose_questions_and_options_are_still_there()
    {
        long form = await Forms.OpenAsync(content => content.Questions.AddRange(
            [FormCast.Question(FormQuestionKind.Number, "How many?"), FormCast.Choice((FormQuestionKind.MultipleChoice, "Where?"), "Web", "Print", "Radio")]));
        FormFilling filling = await FillAsync(form);
        filling.Answers[2].Number = 3;
        FormCast.Pick(filling.Answers[3], 0, 1);
        await SaveAsync(form, filling);
        await Forms.ChangeAsync(form, content =>
        {
            content.Questions[3].Options = content.Questions[3].Options.Skip(1).ToList();
            content.Questions.RemoveAt(2);
        });

        FormFilling found = new(await Forms.ReadAsync(Cast.Omar, form), DateOnly.MinValue);
        found.Restore((await ReadAsync(Cast.Omar, form))!.Answers);

        Assert.Equal(("A banner", "Print"), (found.Answers[0].Line, Assert.Single(found.Answers[2].PickedOptions).Name));
        long task = (await Forms.Of(Cast.Omar).SendAsync(found.ToSubmission(), Ct)).TaskId;
        Assert.DoesNotContain("How many?", (await Cast.Mona.Tasks.GetTaskAsync(task, Ct)).Description);
    }

    [Fact]
    public async Task A_hidden_questions_answer_is_kept_and_not_sent()
    {
        long form = await Forms.OpenAsync(content =>
        {
            FormQuestionForm channel = FormCast.Choice((FormQuestionKind.SingleChoice, "Where?"), "Web", "Print");
            content.Questions.AddRange([channel, FormCast.ShownFor(FormCast.Question(FormQuestionKind.ShortText, "Which paper?"), (channel, [1]))]);
        });
        FormFilling filling = await FillAsync(form);
        filling.Answers[3].Line = "Matt";
        await SaveAsync(form, filling);

        Assert.Contains((await ReadAsync(Cast.Omar, form))!.Answers, answer => answer.Text == "Matt");
        Assert.DoesNotContain(filling.ToSubmission().Answers, answer => answer.Text == "Matt");
    }

    [Fact]
    public async Task Sending_keeps_the_files_sent_and_clears_the_draft_with_the_others()
    {
        long form = await Forms.OpenAsync(AskForMore);
        FormFilling filling = await FillAsync(form);
        long sent = await UploadAsync(form);
        long left = await UploadAsync(form);
        filling.Answers[3].Files = [new AnswerFile("hero.png", sent), new AnswerFile("hero.png", left)];
        await SaveAsync(form, filling);
        filling.Answers[3].Files = [new AnswerFile("hero.png", sent)];

        long task = (await Forms.Of(Cast.Omar).SendAsync(filling.ToSubmission(), Ct)).TaskId;

        Assert.Null(await ReadAsync(Cast.Omar, form));
        Assert.Equal(sent, Assert.Single((await Cast.Mona.Tasks.GetTaskAsync(task, Ct)).Attachments!).Id);
        Assert.Equal([sent], await AttachmentIdsAsync());
    }

    [Fact]
    public async Task A_discarded_draft_is_gone_with_its_files()
    {
        long form = await Forms.OpenAsync(AskForMore);
        FormFilling filling = await FillAsync(form);
        filling.Answers[3].Files = [new AnswerFile("hero.png", await UploadAsync(form))];
        await SaveAsync(form, filling);

        await Drafts(Cast.Mona).DiscardFormDraftAsync(form, Ct);
        Assert.NotNull(await ReadAsync(Cast.Omar, form));
        await Drafts(Cast.Omar).DiscardFormDraftAsync(form, Ct);

        Assert.Null(await ReadAsync(Cast.Omar, form));
        Assert.Empty(await AttachmentIdsAsync());
    }

    [Fact]
    public async Task The_list_of_drafts_throws_the_answers_to_a_form_away_and_a_text_is_not_kept_in_their_place()
    {
        long form = await Forms.OpenAsync(AskForMore);
        await SaveAsync(form, await FillAsync(form));
        IDraftService drafts = Cast.Workspace.Server.Api<IDraftService>(Cast.Omar.Browser);
        DraftPlace place = Assert.Single(await ListAsync(Cast.Omar)).Place;

        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownForm, () => drafts.SaveDraftAsync(new SaveDraftForm { Place = place, Text = "Words", BaseVersion = 1 }, Ct));
        Assert.Null((await drafts.GetDraftAsync(place, Ct)).Draft);
        Assert.NotNull(await ReadAsync(Cast.Omar, form));
        await drafts.DiscardDraftAsync(place, Ct);

        Assert.Null(await ReadAsync(Cast.Omar, form));
    }

    [Fact]
    public async Task Someone_elses_file_is_not_kept_and_answers_too_long_together_are_refused()
    {
        long form = await Forms.OpenAsync(AskForMore);
        FormFilling filling = await FillAsync(form);
        filling.Answers[3].Files = [new AnswerFile("hero.png", await UploadAsync(form, Cast.Mona))];
        await SaveAsync(form, filling);
        Assert.DoesNotContain((await ReadAsync(Cast.Omar, form))!.Answers, answer => answer.Files is not null);

        filling.Answers[2].Text = new string('a', TaskItem.MAX_DESCRIPTION_LENGTH + 1);
        await TestWorkspace.AssertRefusedAsync(Refusal.AnswersTooLong, () => SaveAsync((form, 1), filling));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownForm, () => Drafts(Cast.Omar).SaveFormDraftAsync(new SaveFormDraftForm { Key = Guid.NewGuid() }, Ct));
    }

    [Fact]
    public async Task A_screen_with_the_form_as_it_was_keeps_the_answers_to_questions_added_since()
    {
        long form = await Forms.OpenAsync();
        FormFilling older = await FillAsync(form);
        long version = await SaveAsync(form, older);
        await Forms.ChangeAsync(form, AskForMore);
        FormFilling newer = await FillAsync(form);
        newer.Answers[2].Text = "Families";
        newer.Answers[3].Files = [new AnswerFile("hero.png", await UploadAsync(form))];
        version = await SaveAsync((form, version), newer);
        older.Answers[0].Line = "A poster";

        version = await SaveAsync((form, version), older);

        FormFilling found = new(await Forms.ReadAsync(Cast.Omar, form), DateOnly.MinValue);
        found.Restore((await ReadAsync(Cast.Omar, form))!.Answers);
        Assert.Equal(("A poster", "Families"), (found.Answers[0].Line, found.Answers[2].Text));
        Assert.Equal(newer.Answers[3].Files, found.Answers[3].Files);
        newer.Answers[2].Text = string.Empty;
        await SaveAsync((form, version), newer);
        Assert.DoesNotContain((await ReadAsync(Cast.Omar, form))!.Answers, answer => answer.Text == "Families");
    }

    [Fact]
    public async Task Two_first_saves_at_once_make_one_draft()
    {
        long form = await Forms.OpenAsync();
        FormFilling one = await FillAsync(form);
        FormFilling two = await FillAsync(form);
        two.Answers[0].Line = "A poster";

        await Task.WhenAll(SaveAsync(form, one), SaveAsync(form, two));

        Assert.Equal(2, (await ReadAsync(Cast.Omar, form))!.Version);
        Assert.Single(await ListAsync(Cast.Omar));
    }

    [Fact]
    public async Task A_save_that_meets_the_sending_leaves_no_draft()
    {
        long form = await Forms.OpenAsync();
        FormFilling filling = await FillAsync(form);
        long version = await SaveAsync(form, filling);
        FormSubmission submission = filling.ToSubmission();
        filling.Answers[0].Line = "A poster";

        Task<Exception?> save = Record.ExceptionAsync(() => SaveAsync((form, version), filling)).AsTask();
        await Task.WhenAll(save, Forms.Of(Cast.Omar).SendAsync(submission, Ct));

        Assert.True(await save is null or RefusedException { Reason: Refusal.DraftGone });
        Assert.Null(await ReadAsync(Cast.Omar, form));
    }

    [Fact]
    public async Task Purging_the_project_drops_the_files_of_its_drafts()
    {
        await Cast.DisposeAsync();
        Use(await ArtTeamCast.StartWithWorkersAsync(Postgres));
        long form = await Forms.OpenAsync(AskForMore);
        FormFilling filling = await FillAsync(form);
        filling.Answers[3].Files = [new AnswerFile("hero.png", await UploadAsync(form))];
        await SaveAsync(form, filling);
        IDeletionService deletion = Cast.Workspace.Server.Api<IDeletionService>(Cast.Workspace.Admin.Browser);
        await deletion.DeleteProjectAsync(Cast.ProjectId, Ct);
        Assert.NotEmpty(Cast.Workspace.Server.Files.Keys);

        await deletion.PurgeAsync(new DeletedItemForm { Kind = DeletedKind.Project, Id = Cast.ProjectId }, Ct);

        await Cast.Workspace.RunJobsUntilFilesKeptAsync(0);
        Assert.Empty(await ListAsync(Cast.Omar));
    }

    [Fact]
    public async Task An_agent_has_no_tool_for_drafts_of_forms()
    {
        await using TestWorkspace workspace = await TestWorkspace.StartWithAgentToolsAsync(Postgres);
        TestWorkspace.Member person = await workspace.AddPersonAsync("Huda Karim");
        AgentClientCalls.Connected connected = await workspace.Server.Agents.ConnectAsync(person.Browser);
        await using McpClient agent = await workspace.Server.Agents.OpenMcpAsync(connected.AccessToken);

        Assert.DoesNotContain(await agent.ListToolsAsync(cancellationToken: Ct), tool => tool.Name.Contains("draft", StringComparison.OrdinalIgnoreCase));
    }

    private static void AskForMore(FormContentForm content) =>
        content.Questions.AddRange([FormCast.Question(FormQuestionKind.LongText, "Who is it for?"), FormCast.Question(FormQuestionKind.Files, "Any files?")]);

    private IFormDraftService Drafts(TestWorkspace.Member member) => Cast.Workspace.Server.Api<IFormDraftService>(member.Browser);

    private Task<IReadOnlyList<DraftSummary>> ListAsync(TestWorkspace.Member member) => Cast.Workspace.Server.Api<IDraftService>(member.Browser).GetMyDraftsAsync(Ct);

    private async Task<FormDraftView?> ReadAsync(TestWorkspace.Member member, long form) => (await Drafts(member).GetFormDraftAsync(await Forms.KeyAsync(form), Ct)).Draft;

    /// <summary>The Form as Omar has filled in its first question.</summary>
    private async Task<FormFilling> FillAsync(long form)
    {
        FormFilling filling = new(await Forms.ReadAsync(Cast.Omar, form), DateOnly.MinValue);
        filling.Answers[0].Line = "A banner";
        return filling;
    }

    private Task<long> SaveAsync(long form, FormFilling filling) => SaveAsync((form, 0), filling);

    private async Task<long> SaveAsync((long FormId, long BaseVersion) draft, FormFilling filling) =>
        await Drafts(Cast.Omar).SaveFormDraftAsync(DraftOf(filling, draft.BaseVersion), Ct);

    private static SaveFormDraftForm DraftOf(FormFilling filling, long baseVersion)
    {
        SaveFormDraftForm save = filling.ToDraft();
        save.BaseVersion = baseVersion;
        return save;
    }

    private async Task<long> UploadAsync(long form, TestWorkspace.Member? by = null) =>
        await new AttachmentCalls(Cast.Workspace, by ?? Cast.Omar).UploadAsync(new AttachmentPlace { FormId = form }, "hero.png");

    private async Task<List<long>> AttachmentIdsAsync()
    {
        await using HasanaDbContext db = Cast.Workspace.OpenDatabase();
        return await db.Attachments.Select(file => file.Id).ToListAsync(Ct);
    }
}
