using System.Net;
using Hasana.Application.AuthenticatorCodes;
using Hasana.Application.Branding;
using Hasana.Application.Calendar;
using Hasana.Application.Refusals;
using Hasana.Application.Settings;
using Hasana.Application.Setup;
using Hasana.Application.SignIn;
using Hasana.Domain.AuthenticatorCodes;
using Hasana.Domain.Calendar;
using Hasana.Domain.Extensions;
using Hasana.Domain.Localisation;
using Hasana.Domain.Organisations;
using Hasana.Domain.People;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Organisations;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Hasana.Server.Apis.Tests;

public sealed class OrganisationSettingsTests(PostgresContainer postgres)
{
    private const string MEMBER_EMAIL = "sara@alnoor.example";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_new_organisation_starts_with_6_open_tasks_capacity_a_14_day_Backlog_window_and_no_presets()
    {
        await using Install install = await SetUpAsync();

        OrganisationSettings settings = await install.Admin.GetAsync(Ct);

        Assert.Equal(6, settings.MemberCapacity);
        Assert.Equal(1, settings.GoalYearStartMonth);
        Assert.Equal(14, settings.BacklogCompletionWindowDays);
        Assert.Empty(settings.DueDateReasonPresets);
        Assert.Equal((true, 8), (settings.IsPushOn, settings.ReminderHour));
        Assert.Equal(Organisation.DEFAULT_ATTACHMENT_SIZE_LIMIT_MEGABYTES, settings.AttachmentSizeLimitMegabytes);
        Assert.False(settings.IsAuthenticatorCodeRequired);
        Assert.Equal(UploadCeiling.DEFAULT_MEGABYTES, settings.UploadCeilingMegabytes);
        Assert.Empty(await install.Admin.GetChangesAsync(Ct));
    }

    [Fact]
    public async Task A_workspace_admins_change_applies_at_once_for_every_member()
    {
        await using Install install = await SetUpAsync();

        await install.Admin.ChangeAsync(await install.FormAsync(form =>
        {
            form.MemberCapacity = 8;
            form.BacklogCompletionWindowDays = 30;
            form.DueDateReasonPresets = ["  Scope changed ", "Waiting on another team"];
            form.AttachmentSizeLimitMegabytes = 50;
        }), Ct);

        OrganisationSettings seenByMember = await install.Member.GetAsync(Ct);
        Assert.Equal(8, seenByMember.MemberCapacity);
        Assert.Equal(30, seenByMember.BacklogCompletionWindowDays);
        Assert.Equal(["Scope changed", "Waiting on another team"], seenByMember.DueDateReasonPresets);
        Assert.Equal(50, seenByMember.AttachmentSizeLimitMegabytes);
    }

    [Fact]
    public async Task Every_setting_change_is_listed_with_who_what_from_to_and_when_newest_first()
    {
        await using Install install = await SetUpAsync();
        await install.Admin.ChangeAsync(await install.FormAsync(form => form.MemberCapacity = 8), Ct);
        install.Server.Clock.Advance(TimeSpan.FromHours(2));

        await install.Admin.ChangeAsync(await install.FormAsync(form => form.DueDateReasonPresets = ["Scope changed"]), Ct);

        IReadOnlyList<SettingChange> changes = await install.Admin.GetChangesAsync(Ct);
        Assert.Equal(
            [
                (OrganisationSetting.DueDateReasonPresets, (string[])[], (string[])["Scope changed"], HasanaServer.START.AddHours(2)),
                (OrganisationSetting.MemberCapacity, ["6"], ["8"], HasanaServer.START),
            ],
            changes.Select(change => (change.Setting, change.From.ToArray(), change.To.ToArray(), change.ChangedAt)));
        Assert.All(changes, change => Assert.Equal("Huda Al-Harbi", change.ChangedBy));
    }

    [Fact]
    public async Task Changing_the_month_goal_years_start_is_listed_by_its_number()
    {
        await using Install install = await SetUpAsync();

        await install.Admin.ChangeAsync(await install.FormAsync(form => form.GoalYearStartMonth = 4), Ct);

        SettingChange change = Assert.Single(await install.Admin.GetChangesAsync(Ct));
        Assert.Equal((OrganisationSetting.GoalYearStart, "1", "4"), (change.Setting, change.From.Single(), change.To.Single()));
        Assert.Equal(4, (await install.Member.GetAsync(Ct)).GoalYearStartMonth);
    }

    [Fact]
    public async Task Turning_push_off_for_everyone_and_moving_the_Reminder_hour_are_listed()
    {
        await using Install install = await SetUpAsync();

        await install.Admin.ChangeAsync(await install.FormAsync(form => (form.IsPushOn, form.ReminderHour) = (false, 10)), Ct);

        Assert.Equal([(OrganisationSetting.PushMessages, "True", "False"), (OrganisationSetting.ReminderHour, "8", "10")],
            (await install.Admin.GetChangesAsync(Ct)).Select(change => (change.Setting, change.From.Single(), change.To.Single())).OrderBy(change => change.Setting));
        OrganisationSettings settings = await install.Admin.GetAsync(Ct);
        Assert.Equal((false, 10), (settings.IsPushOn, settings.ReminderHour));
    }

    [Fact]
    public async Task Figures_about_named_people_are_on_at_first_and_turning_them_off_is_listed()
    {
        await using Install install = await SetUpAsync();
        Assert.True((await install.Admin.GetAsync(Ct)).HasNamedFigures);

        await install.Admin.ChangeAsync(await install.FormAsync(form => form.HasNamedFigures = false), Ct);

        SettingChange change = Assert.Single(await install.Admin.GetChangesAsync(Ct));
        Assert.Equal((OrganisationSetting.NamedFigures, "True", "False"), (change.Setting, change.From.Single(), change.To.Single()));
        Assert.False((await install.Member.GetAsync(Ct)).HasNamedFigures);
    }

    [Fact]
    public async Task Another_time_zone_work_week_and_default_language_apply_at_once_and_are_listed()
    {
        await using Install install = await SetUpAsync();

        await install.Admin.ChangeAsync(await install.FormAsync(form =>
        {
            form.TimeZone = "Europe/London";
            form.WorkWeek = [DayOfWeek.Friday, DayOfWeek.Monday, DayOfWeek.Friday];
            form.DefaultLanguage = Language.ENGLISH;
        }), Ct);

        CalendarSettings calendar = await install.Server.Api<IWorkingCalendarService>(install.AdminBrowser).GetCalendarSettingsAsync(Ct);
        Assert.Equal("Europe/London", calendar.TimeZone);
        Assert.Equal([DayOfWeek.Monday, DayOfWeek.Friday], calendar.WorkWeek);
        Assert.Equal(Language.ENGLISH, (await install.Server.Api<IOrganisationBrandingService>(new CookieContainer()).GetAsync(Ct)).DefaultLanguage);
        Assert.Equal(
            ["TimeZone: Asia/Riyadh > Europe/London", "WorkWeek: Sunday Monday Tuesday Wednesday Thursday > Monday Friday", "DefaultLanguage: ar > en"],
            (await install.Admin.GetChangesAsync(Ct)).OrderBy(change => change.Setting).Select(change => $"{change.Setting}: {string.Join(' ', change.From)} > {string.Join(' ', change.To)}"));
    }

    [Fact]
    public async Task Time_zone_work_week_and_default_language_are_checked_as_at_setup()
    {
        await using Install install = await SetUpAsync();

        await install.AssertRefusedAsync(Refusal.UnknownTimeZone, form => form.TimeZone = "Mars/Olympus");
        await install.AssertRefusedAsync(Refusal.InvalidWorkWeek, form => form.WorkWeek = []);
        await install.AssertRefusedAsync(Refusal.UnlistedLanguage, form => form.DefaultLanguage = null);
    }

    [Fact]
    public async Task A_change_that_does_not_say_what_all_the_settings_were_is_refused()
    {
        await using Install install = await SetUpAsync();

        await install.AssertRefusedAsync(Refusal.IncompleteSettingsBefore, form => form.Before = null!);
        await install.AssertRefusedAsync(Refusal.IncompleteSettingsBefore, form => form.Before = new OrganisationSettingValues());
        await install.AssertRefusedAsync(Refusal.IncompleteSettingsBefore, form => form.Before = form.Before with { TimeZone = null! });
        await install.AssertRefusedAsync(Refusal.IncompleteSettingsBefore, form => form.Before = form.Before with { WorkWeek = null! });
        await install.AssertRefusedAsync(Refusal.IncompleteSettingsBefore, form => form.Before = form.Before with { DefaultLanguage = null! });
        await install.AssertRefusedAsync(Refusal.IncompleteSettingsBefore, form => form.Before = form.Before with { DueDateReasonPresets = null! });
    }

    [Fact]
    public async Task Saving_leaves_what_another_admin_changed_meanwhile_unless_it_changes_the_same_setting()
    {
        await using Install install = await SetUpAsync();
        OrganisationSettingsForm opened = await install.FormAsync(form => form.ReminderHour = 10);
        OrganisationSettingsForm same = await install.FormAsync(form => (form.BacklogCompletionWindowDays, form.MemberCapacity) = (60, 9));
        await install.Admin.ChangeAsync(await install.FormAsync(form => form.BacklogCompletionWindowDays = 45), Ct);

        await install.Admin.ChangeAsync(opened, Ct);
        RefusedException refused = await Assert.ThrowsAsync<RefusedException>(() => install.Admin.ChangeAsync(same, Ct));

        Assert.Equal(Refusal.OrganisationSettingChangedMeanwhile, refused.Reason);
        OrganisationSettings settings = await install.Admin.GetAsync(Ct);
        Assert.Equal((45, 10, 6), (settings.BacklogCompletionWindowDays, settings.ReminderHour, settings.MemberCapacity));
        Assert.Equal(2, (await install.Admin.GetChangesAsync(Ct)).Count);
    }

    [Fact]
    public async Task Of_admins_who_change_one_setting_at_once_only_the_first_is_saved()
    {
        await using Install install = await SetUpAsync();
        List<OrganisationSettingsForm> forms = [];
        foreach (int hour in new[] { 10, 11, 12, 13 })
            forms.Add(await install.FormAsync(form => form.ReminderHour = hour));

        Exception?[] refused = await Task.WhenAll(forms.Select(form => Record.ExceptionAsync(() => install.Admin.ChangeAsync(form, Ct)).AsTask()));

        Assert.Equal(3, refused.OfType<RefusedException>().Count(refusal => refusal.Reason == Refusal.OrganisationSettingChangedMeanwhile));
        Assert.Single(await install.Admin.GetChangesAsync(Ct));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(24)]
    public async Task The_Reminder_hour_is_an_hour_of_the_day(int hour)
    {
        await using Install install = await SetUpAsync();

        await install.AssertRefusedAsync(Refusal.InvalidReminderHour, form => form.ReminderHour = hour);
    }

    [Fact]
    public async Task Requiring_authenticator_codes_and_lifting_it_are_listed_as_setting_changes()
    {
        await using Install install = await SetUpAsync();
        await install.AdminAddsACodeAsync();
        await install.Admin.ChangeAsync(await install.FormAsync(form => form.IsAuthenticatorCodeRequired = true), Ct);
        install.Server.Clock.Advance(TimeSpan.FromHours(1));
        await install.Admin.ChangeAsync(await install.FormAsync(form => form.IsAuthenticatorCodeRequired = false), Ct);

        IReadOnlyList<SettingChange> changes = await install.Admin.GetChangesAsync(Ct);

        Assert.Equal(
            [
                (OrganisationSetting.AuthenticatorCodeRequirement, "True", "False", HasanaServer.START.AddHours(1)),
                (OrganisationSetting.AuthenticatorCodeRequirement, "False", "True", HasanaServer.START),
            ],
            changes.Select(change => (change.Setting, change.From.Single(), change.To.Single(), change.ChangedAt)));
        Assert.False((await install.Member.GetAsync(Ct)).IsAuthenticatorCodeRequired);
    }

    [Fact]
    public async Task Saving_unchanged_settings_lists_nothing()
    {
        await using Install install = await SetUpAsync();

        await install.Admin.ChangeAsync((await install.Admin.GetAsync(Ct)).ToForm(), Ct);

        Assert.Empty(await install.Admin.GetChangesAsync(Ct));
    }

    [Fact]
    public async Task A_change_keeps_the_name_its_workspace_admin_had_when_they_made_it()
    {
        await using Install install = await SetUpAsync();
        await install.Admin.ChangeAsync(await install.FormAsync(form => form.MemberCapacity = 8), Ct);

        using (IServiceScope scope = install.Server.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<HasanaDbContext>().People
                .Where(person => person.Name == "Huda Al-Harbi")
                .ExecuteUpdateAsync(person => person.SetProperty(name => name.Name, "Huda Al-Otaibi"), Ct);
        }

        Assert.Equal("Huda Al-Harbi", Assert.Single(await install.Admin.GetChangesAsync(Ct)).ChangedBy);
    }

    [Fact]
    public async Task Due_date_reason_presets_are_added_renamed_reordered_and_removed_while_past_changes_keep_what_they_recorded()
    {
        await using Install install = await SetUpAsync();
        string[][] steps =
        [
            ["Scope changed", "Waiting on another team"],
            ["Scope grew", "Waiting on another team"],
            ["Waiting on another team", "Scope grew"],
            ["Waiting on another team"],
        ];

        foreach (string[] presets in steps)
            await install.Admin.ChangeAsync(await install.FormAsync(form => form.DueDateReasonPresets = presets), Ct);

        Assert.Equal(["Waiting on another team"], (await install.Admin.GetAsync(Ct)).DueDateReasonPresets);
        IEnumerable<string[]> recorded = (await install.Admin.GetChangesAsync(Ct)).Reverse().Select(change => change.To.ToArray());
        Assert.Equal(steps, recorded);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task Member_capacity_must_be_a_positive_number(int capacity)
    {
        await using Install install = await SetUpAsync();

        await install.AssertRefusedAsync(Refusal.InvalidMemberCapacity, form => form.MemberCapacity = capacity);
    }

    [Fact]
    public async Task The_Backlog_completion_window_must_be_at_least_1_day()
    {
        await using Install install = await SetUpAsync();

        await install.AssertRefusedAsync(Refusal.InvalidBacklogCompletionWindow, form => form.BacklogCompletionWindowDays = 0);
    }

    [Theory]
    [InlineData(Refusal.DuplicateDueDateReasonPreset, "Scope changed", " scope CHANGED ")]
    [InlineData(Refusal.InvalidDueDateReasonPreset, "Scope changed", "   ")]
    [InlineData(Refusal.OtherDueDateReasonPreset, "Scope changed", " O ther ")]
    [InlineData(Refusal.OtherDueDateReasonPreset, "أخرى", "Scope changed")]
    public async Task Each_preset_needs_a_name_of_its_own(Refusal refusal, string first, string second)
    {
        await using Install install = await SetUpAsync();

        await install.AssertRefusedAsync(refusal, form => form.DueDateReasonPresets = [first, second]);
    }

    [Fact]
    public async Task The_attachment_size_limit_cannot_exceed_the_installs_upload_ceiling()
    {
        await using Install install = await SetUpAsync(uploadCeilingMegabytes: 40);

        await install.AssertRefusedAsync(Refusal.InvalidAttachmentSizeLimit, form => form.AttachmentSizeLimitMegabytes = 41);
        await install.Admin.ChangeAsync(await install.FormAsync(form => form.AttachmentSizeLimitMegabytes = 40), Ct);

        OrganisationSettings settings = await install.Admin.GetAsync(Ct);
        Assert.Equal(40, settings.AttachmentSizeLimitMegabytes);
        Assert.Equal(40, settings.UploadCeilingMegabytes);
    }

    [Fact]
    public async Task Lowering_the_upload_ceiling_lowers_the_attachment_size_limit_with_it()
    {
        await using Install install = await SetUpAsync(uploadCeilingMegabytes: 10);

        Assert.Equal(10, (await install.Member.GetAsync(Ct)).AttachmentSizeLimitMegabytes);
    }

    [Fact]
    public async Task Saving_after_the_upload_ceiling_lowered_the_attachment_size_limit_lists_nothing_the_admin_did_not_change()
    {
        await using Install install = await SetUpAsync(uploadCeilingMegabytes: 10);

        await install.Admin.ChangeAsync((await install.Admin.GetAsync(Ct)).ToForm(), Ct);
        await install.Admin.ChangeAsync(await install.FormAsync(form => form.AttachmentSizeLimitMegabytes = 5), Ct);

        SettingChange change = Assert.Single(await install.Admin.GetChangesAsync(Ct));
        Assert.Equal((OrganisationSetting.AttachmentSizeLimit, "10", "5"), (change.Setting, change.From.Single(), change.To.Single()));
    }

    [Fact]
    public async Task Only_workspace_admins_change_settings_or_read_the_change_list()
    {
        await using Install install = await SetUpAsync();

        RefusedException change = await Assert.ThrowsAsync<RefusedException>(async () =>
            await install.Member.ChangeAsync(await install.FormAsync(form => form.MemberCapacity = 1), Ct));
        RefusedException changes = await Assert.ThrowsAsync<RefusedException>(() => install.Member.GetChangesAsync(Ct));

        Assert.Equal(Refusal.NotWorkspaceAdmin, change.Reason);
        Assert.Equal(Refusal.NotWorkspaceAdmin, changes.Reason);
        Assert.Equal(6, (await install.Admin.GetAsync(Ct)).MemberCapacity);
        Assert.Empty(await install.Admin.GetChangesAsync(Ct));
    }

    /// <summary>
    ///     A set-up install with the workspace admin signed in in one browser and a member, who is not a workspace
    ///     admin, in another; with the install's upload ceiling set when <paramref name="uploadCeilingMegabytes" /> is.
    /// </summary>
    private async Task<Install> SetUpAsync(int? uploadCeilingMegabytes = null)
    {
        HasanaSession server = HasanaServer.Start(postgres, uploadCeilingMegabytes is { } ceiling
            ? builder =>
            {
                HasanaServer.WebOnly(builder);
                builder.UseSetting(UploadCeiling.KEY, ceiling.ToInvariantString());
            }
        : null);
        CookieContainer adminBrowser = new();
        await server.Api<ISetupService>(adminBrowser).SetUpAsync(SetupTests.Form(), Ct);
        await AddMemberAsync(server);
        CookieContainer memberBrowser = new();
        await server.Api<ISignInService>(memberBrowser).SignInAsync(new PasswordSignIn { Email = MEMBER_EMAIL, Password = SetupTests.PASSWORD }, Ct);
        return new Install(server, adminBrowser, server.Api<IOrganisationSettingsService>(adminBrowser), server.Api<IOrganisationSettingsService>(memberBrowser));
    }

    /// <summary>Adds a person with a password account who is not a workspace admin, as an accepted invite would.</summary>
    private static async Task AddMemberAsync(HasanaSession server)
    {
        await using HasanaDbContext db = server.OpenDatabase();
        Person member = new() { Name = "Sara Al-Qahtani", Email = MEMBER_EMAIL, CreatedAt = HasanaServer.START };
        member.PasswordHash = new PasswordHasher<Person>(Options.Create(new PasswordHasherOptions { IterationCount = 1 })).HashPassword(member, SetupTests.PASSWORD);
        db.People.Add(member);
        await db.SaveChangesAsync(Ct);
    }

    /// <summary>A set-up server and the settings API as its workspace admin and as a member call it.</summary>
    private sealed record Install(HasanaSession Server, CookieContainer AdminBrowser, IOrganisationSettingsService Admin, IOrganisationSettingsService Member) : IAsyncDisposable
    {
        public ValueTask DisposeAsync() => Server.DisposeAsync();

        /// <summary>The settings as they stand, changed by <paramref name="change" />.</summary>
        public async Task<OrganisationSettingsForm> FormAsync(Action<OrganisationSettingsForm> change)
        {
            OrganisationSettingsForm form = (await Admin.GetAsync(Ct)).ToForm();
            change(form);
            return form;
        }

        /// <summary>The workspace admin adds an authenticator code, so requiring codes does not hold them back.</summary>
        public async Task AdminAddsACodeAsync()
        {
            IAuthenticatorCodeService codes = Server.Api<IAuthenticatorCodeService>(AdminBrowser);
            AuthenticatorSetup setup = await codes.StartSetupAsync(Ct);
            string code = new AuthenticatorSecret(setup.Secret).CodeAt(AuthenticatorSecret.StepAt(Server.Clock.GetUtcNow()));
            await codes.AddAsync(new AddAuthenticatorCodeForm { Secret = setup.Secret, Password = SetupTests.PASSWORD, Code = code }, Ct);
        }

        /// <summary>Checks the workspace admin's form, changed by <paramref name="change" />, is refused and changes nothing.</summary>
        public async Task AssertRefusedAsync(Refusal expected, Action<OrganisationSettingsForm> change)
        {
            OrganisationSettings before = await Admin.GetAsync(Ct);
            RefusedException refusal = await Assert.ThrowsAsync<RefusedException>(async () => await Admin.ChangeAsync(await FormAsync(change), Ct));

            Assert.Equal(expected, refusal.Reason);
            Assert.Equivalent(before, await Admin.GetAsync(Ct));
            Assert.Empty(await Admin.GetChangesAsync(Ct));
        }
    }
}
