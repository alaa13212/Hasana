using AngleSharp.Dom;
using Bunit;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Tests.Extensions;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

public sealed class ProjectFieldsTests : LocalisedContextBase
{
    private readonly List<CustomFieldSummary> _fields =
    [
        new CustomFieldSummary(1, "Notes", CustomFieldKind.Text, []),
        new CustomFieldSummary(3, "Size", CustomFieldKind.Dropdown, [new CustomFieldOptionSummary(10, "Small"), new CustomFieldOptionSummary(11, "Large")]),
        new CustomFieldSummary(4, "Retired", CustomFieldKind.Number, [], false),
    ];

    private readonly StubBrowserDragging _dragging = new();
    private readonly StubChangeFeed _changes = new();

    public ProjectFieldsTests()
    {
        Services.AddSingleton<IBrowserElements>(new StubBrowserElements());
        Services.AddSingleton<IBrowserDragging>(_dragging);
        Services.AddSingleton<IChangeFeed>(_changes);
        Server.Answer<ICustomFieldService, IReadOnlyList<CustomFieldSummary>>(service => service.GetProjectFieldsAsync(0, default), _fields);
    }

    [Theory]
    [InlineData("en", "Fields", "New custom field", "Copy a field", "Off the list", "Put back", "Text")]
    [InlineData("ar", "الحقول", "حقل مخصص جديد", "نسخ حقل", "خارج القائمة", "إعادة", "نص")]
    public void The_list_speaks_its_language_and_fits_a_phone(string code, string heading, string create, string copy, string offList, string putBack, string kind)
    {
        UseLanguage(code);
        Server.Answer<ICustomFieldService, IReadOnlyList<CloneableField>>(service => service.GetCloneableFieldsAsync(0, default),
            [new CloneableField(9, "Risk", CustomFieldKind.Text, "Ideas")]);

        IRenderedComponent<ProjectFields> list = Show();

        Assert.Equal(heading, list.Find("#project-fields-section h2").TextContent);
        Assert.Equal(create, list.Find("#new-field-open").TextContent.Trim());
        Assert.Equal(copy, list.Find("#copy-field-open").TextContent.Trim());
        Assert.Equal(offList, list.Find("#fields-off-list h3").TextContent);
        Assert.Equal(putBack, list.Find("#relist-field-4").TextContent.Trim());
        Assert.Contains(kind, list.Find("#project-fields li").TextContent);
        Assert.Empty(list.FindAll("#move-up, [id$=-up], [id$=-down]"));
        AssertFitsAPhone(list);
    }

    [Theory]
    [InlineData("en", "Only people who work on Art's projects can change this.")]
    [InlineData("ar", "يستطيع تغيير هذا العاملون على مشاريع Art فقط.")]
    public void Someone_who_may_not_change_the_fields_reads_them_and_is_told_who_may(string code, string note)
    {
        UseLanguage(code);

        IRenderedComponent<ProjectFields> list = Show(canEdit: false);

        Assert.Equal(note, list.Find("#project-fields-note").TextContent);
        Assert.Equal(["Notes", "Size"], list.FindAll("#project-fields li bdi").Select(name => name.TextContent));
        Assert.Empty(list.FindAll("#fields-off-list"));
        Assert.Empty(list.FindAll("#new-field-open, #copy-field-open, #field-handle-1, #edit-field-1-open, #unlist-field-1, #relist-field-4"));
        Assert.Empty(Server.CallsTo<ICustomFieldService>(service => service.GetCloneableFieldsAsync(0, default)));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void Taking_a_field_a_rule_uses_off_the_list_names_the_rule_first(string code)
    {
        UseLanguage(code);
        Server.AnswerOneRuleUse();
        IRenderedComponent<ProjectFields> list = Show();

        list.Find("#unlist-field-1").Click();

        list.AssertNamesRuleUse(Server, ("field-rules-rules", RuleThing.Field, [1]));
        Assert.Empty(Server.Sent<ICustomFieldService, FieldListingForm>(service => service.SetFieldListingAsync(default!, default)));
        list.Find("#field-rules-confirm").Click();
        Assert.Single(Server.Sent<ICustomFieldService, FieldListingForm>(service => service.SetFieldListingAsync(default!, default)));
    }

    [Fact]
    public async Task Listed_fields_are_moved_by_the_arrow_keys_on_their_handles_and_by_dragging()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectFields> list = Show();

        Assert.Equal(["1", "3"], list.FindAll("#project-fields > li").Select(row => row.GetAttribute("data-drag-id")));
        list.Find("#field-handle-1").KeyDown(new KeyboardEventArgs { Key = "ArrowUp" });
        list.Find("#field-handle-1").KeyDown(new KeyboardEventArgs { Key = "ArrowDown" });
        await list.InvokeAsync(() => _dragging.DropOnFirstAsync(new ItemDrop(3, null, 1)));

        Assert.Equal([(1L, 1), (3L, -1)],
            Server.Sent<ICustomFieldService, MoveCustomFieldForm>(service => service.MoveCustomFieldAsync(default!, default))
                .Select(move => (move.FieldId, move.Places)));
    }

    [Fact]
    public void A_field_is_taken_off_the_list_and_one_off_it_is_put_back()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectFields> list = Show();

        Assert.Equal("Take \u2068Notes\u2069 off the list", list.Find("#unlist-field-1").GetAttribute("aria-label"));
        list.Find("#unlist-field-1").Click();
        list.Find("#relist-field-4").Click();

        Assert.Equal([(1L, false), (4L, true)],
            Server.Sent<ICustomFieldService, FieldListingForm>(service => service.SetFieldListingAsync(default!, default))
                .Select(listing => (listing.FieldId, listing.IsListed)));
    }

    [Fact]
    public void A_field_is_created_in_the_project_with_a_name_a_kind_and_for_a_dropdown_its_options_in_the_order_given()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectFields> list = Show();

        Assert.Empty(list.FindAll("#new-field-options-add"));
        list.Find("#new-field-name").Change("Risk");
        list.Find("#new-field-kind").Change(((int)CustomFieldKind.Dropdown).ToString());
        list.Find("#new-field-options-add").Click();
        list.Find("#new-field-options-add").Click();
        list.Find("#new-field-options-0").Change("High");
        list.Find("#new-field-options-1").Change("Low");
        list.Find("#new-field-options-1-handle").KeyDown(new KeyboardEventArgs { Key = "ArrowUp" });
        list.Find("#new-field-form").Submit();

        NewCustomFieldForm sent = Assert.Single(Server.Sent<ICustomFieldService, NewCustomFieldForm>(service => service.CreateCustomFieldAsync(default!, default)));
        Assert.Equal((5L, "Risk", CustomFieldKind.Dropdown), (sent.ProjectId, sent.Name, sent.Kind));
        Assert.Equal(["Low", "High"], sent.OptionNames);
    }

    [Theory]
    [InlineData("en", "A project can have at most 100 custom fields, including those off its list.")]
    [InlineData("ar", "لا يزيد المشروع على 100 حقل مخصص، ومنها ما هو خارج القائمة.")]
    public void A_project_with_the_most_fields_it_may_have_says_so_in_place_of_the_buttons_that_add_one(string code, string words)
    {
        UseLanguage(code);
        Server.Answer<ICustomFieldService, IReadOnlyList<CloneableField>>(service => service.GetCloneableFieldsAsync(0, default),
            [new CloneableField(9, "Risk", CustomFieldKind.Text, "Ideas")]);
        _fields.AddRange(Enumerable.Range(5, 96).Select(id => new CustomFieldSummary(id, $"Field {id}", CustomFieldKind.Text, [])));
        Assert.Empty(Show().FindAll("#project-fields-full"));
        _fields.Add(new CustomFieldSummary(101, "The last", CustomFieldKind.Text, []));

        IRenderedComponent<ProjectFields> list = Show();

        Assert.Equal(words, list.Find("#project-fields-full").TextContent);
        Assert.Empty(list.FindAll("#new-field-open, #copy-field-open"));
        Assert.NotEmpty(list.FindAll("#edit-field-1-open"));
        AssertFitsAPhone(list);
    }

    [Theory]
    [InlineData("en", "A dropdown can have at most 500 options.")]
    [InlineData("ar", "لا تزيد القائمة المنسدلة على 500 خيار.")]
    public void A_Dropdown_with_the_most_options_it_may_have_says_so_in_place_of_the_button_that_adds_one(string code, string words)
    {
        UseLanguage(code);
        _fields[1] = _fields[1] with { Options = Enumerable.Range(1, 499).Select(id => new CustomFieldOptionSummary(id, $"Option {id}")).ToList() };
        IRenderedComponent<ProjectFields> list = Show();

        list.Find("#edit-field-3-options-add").Click();

        Assert.Equal(words, list.Find("#edit-field-3-options-full").TextContent);
        Assert.Empty(list.FindAll("#edit-field-3-options-add"));
        list.Find("#edit-field-3-options-499-remove").Click();
        Assert.NotEmpty(list.FindAll("#edit-field-3-options-add"));
    }

    [Fact]
    public void A_field_without_a_name_is_not_sent()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectFields> list = Show();

        list.Find("#new-field-form").Submit();

        Assert.Empty(Server.CallsTo<ICustomFieldService>(service => service.CreateCustomFieldAsync(default!, default)));
    }

    [Fact]
    public void A_field_and_its_options_are_renamed_added_to_and_reordered_without_a_way_to_remove_what_it_has()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectFields> list = Show();

        Assert.Equal("Edit \u2068Size\u2069", list.Find("#edit-field-3-open").GetAttribute("aria-label"));
        list.Find("#edit-field-3-name").Change("T-shirt size");
        list.Find("#edit-field-3-options-add").Click();
        list.Find("#edit-field-3-options-2").Change("Huge");
        list.Find("#edit-field-3-options-1").Change("Big");
        list.Find("#edit-field-3-options-1-handle").KeyDown(new KeyboardEventArgs { Key = "ArrowUp" });

        Assert.Empty(list.FindAll("#edit-field-3-options-0-remove, #edit-field-3-options-1-remove"));
        Assert.NotEmpty(list.FindAll("#edit-field-3-options-2-remove"));
        list.Find("#edit-field-3-form").Submit();

        EditCustomFieldForm sent = Assert.Single(Server.Sent<ICustomFieldService, EditCustomFieldForm>(service => service.EditCustomFieldAsync(default!, default)));
        Assert.Equal((3L, "T-shirt size"), (sent.FieldId, sent.Name));
        Assert.Equal([new FieldOptionAnswer(11, "Big"), new FieldOptionAnswer(10, "Small"), new FieldOptionAnswer(null, "Huge")], sent.Options);
        Assert.Empty(list.FindAll("#edit-field-1-options-add"));
    }

    [Fact]
    public void A_field_of_another_project_is_copied_into_this_one_and_nothing_is_offered_when_there_is_none()
    {
        UseLanguage("en");

        Assert.Empty(Show().FindAll("#copy-field-open"));
        Server.Answer<ICustomFieldService, IReadOnlyList<CloneableField>>(service => service.GetCloneableFieldsAsync(0, default),
            [new CloneableField(9, "Risk", CustomFieldKind.Text, "Ideas")]);
        IRenderedComponent<ProjectFields> list = Show();

        Assert.Contains("Risk · Ideas", list.Find("#copy-field-source").TextContent);
        list.Find("#copy-field-source").Change("1");
        list.Find("#copy-field-form").Submit();

        CloneFieldForm sent = Assert.Single(Server.Sent<ICustomFieldService, CloneFieldForm>(service => service.CloneCustomFieldAsync(default!, default)));
        Assert.Equal((5L, (long?)9L), (sent.ProjectId, sent.FieldId));
    }

    [Theory]
    [InlineData("en", "Choose a field.")]
    [InlineData("ar", "اختر حقلًا.")]
    public void Copying_no_field_asks_for_one(string code, string refusal)
    {
        UseLanguage(code);
        Server.Answer<ICustomFieldService, IReadOnlyList<CloneableField>>(service => service.GetCloneableFieldsAsync(0, default),
            [new CloneableField(9, "Risk", CustomFieldKind.Text, "Ideas")]);
        IRenderedComponent<ProjectFields> list = Show();

        list.Find("#copy-field-form").Submit();

        Assert.Equal(refusal, list.Find("#copy-field-source-refusal").TextContent);
        Assert.Empty(Server.Sent<ICustomFieldService, CloneFieldForm>(service => service.CloneCustomFieldAsync(default!, default)));
    }

    [Theory]
    [InlineData("en", "", "Add at least one option.")]
    [InlineData("en", "Web|", "Name this option.")]
    [InlineData("en", "Web|Print| web ", "Two options are called \u2068Web\u2069.")]
    [InlineData("ar", "", "أضف خيارًا واحدًا على الأقل.")]
    [InlineData("ar", "Web|", "سمِّ هذا الخيار.")]
    [InlineData("ar", "Web|Print| web ", "هناك خياران باسم \u2068Web\u2069.")]
    public void Each_mistake_in_the_options_of_a_Dropdown_has_its_own_words(string code, string options, string refusal)
    {
        UseLanguage(code);
        IRenderedComponent<ProjectFields> list = Show();
        list.Find("#new-field-name").Change("Channel");
        list.Find("#new-field-kind").Change(((int)CustomFieldKind.Dropdown).ToString());
        string[] names = options.Length == 0 ? [] : options.Split('|');
        for (int index = 0; index < names.Length; index++)
        {
            list.Find("#new-field-options-add").Click();
            list.Find($"#new-field-options-{index}").Change(names[index]);
        }

        list.Find("#new-field-form").Submit();

        Assert.Equal(refusal, list.Find("#new-field-options-refusal").TextContent);
        Assert.Empty(Server.Sent<ICustomFieldService, NewCustomFieldForm>(service => service.CreateCustomFieldAsync(default!, default)));
    }

    [Fact]
    public void What_the_server_refuses_is_shown()
    {
        UseLanguage("en");
        Server.Refuse<ICustomFieldService>(service => service.CreateCustomFieldAsync(default!, default), Refusal.DuplicateFieldName);
        Server.Refuse<ICustomFieldService>(service => service.SetFieldListingAsync(default!, default), Refusal.DuplicateFieldName);
        IRenderedComponent<ProjectFields> list = Show();

        list.Find("#new-field-name").Change("Notes");
        list.Find("#new-field-form").Submit();

        Assert.Equal("Another field here already has this name.", list.Find("#new-field-form [role=alert]").TextContent.Trim());

        list.Find("#unlist-field-1").Click();

        IElement sectionAlert = Assert.Single(list.FindAll("#project-fields-section [role=alert]"), alert => alert.Closest("form") is null);
        Assert.Contains("Another field here already has this name.", sectionAlert.TextContent);
    }

    [Fact]
    public void Answers_refused_after_their_dialog_closed_come_back_with_focus_on_what_was_refused()
    {
        StubBrowserElements elements = new();
        Services.AddSingleton<IBrowserElements>(elements);
        TaskCompletionSource<object?> sending = Server.Hold<ICustomFieldService>(service => service.CreateCustomFieldAsync(default!, default));
        IRenderedComponent<ProjectFields> list = Show();
        list.Find("#new-field-name").Change("Notes");
        list.Find("#new-field-form").Submit();
        list.WaitForAssertion(() => Assert.Equal(["new-field"], elements.ClosedDialogs));
        list.Find("#new-field").TriggerEvent("onclose", EventArgs.Empty);
        Assert.Empty(elements.RefusalsGoneTo);

        sending.SetException(new RefusedException(Refusal.DuplicateFieldName));

        list.WaitForAssertion(() => Assert.Contains("new-field-form", elements.RefusalsGoneTo));
        Assert.Equal(["new-field"], elements.OpenedDialogs);
        Assert.Equal("Notes", list.Find("#new-field-name").GetAttribute("value"));
        Assert.NotEmpty(list.FindAll("#new-field-form [data-refusal]"));
    }

    [Fact]
    public void Unlisting_a_field_reloads_the_list_once()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectFields> list = Show();
        Server.ClearCalls();

        list.Find("#unlist-field-1").Click();

        Assert.Single(Server.CallsTo<ICustomFieldService>(service => service.GetProjectFieldsAsync(0, default)));
    }

    [Fact]
    public async Task A_change_by_someone_else_reloads_the_list()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectFields> list = Show();
        Server.Answer<ICustomFieldService, IReadOnlyList<CustomFieldSummary>>(service => service.GetProjectFieldsAsync(0, default),
            [.. _fields, new CustomFieldSummary(8, "Theme", CustomFieldKind.Text, [])]);

        await list.InvokeAsync(() => _changes.RaiseAsync(new LiveItem(LiveItemKind.ProjectFields, 5)));

        Assert.Contains("Theme", list.Find("#project-fields").TextContent);
    }

    private IRenderedComponent<ProjectFields> Show(bool canEdit = true) =>
        Render<ProjectFields>(parameters => parameters.Add(fields => fields.ProjectId, 5).Add(fields => fields.Settings, DefaultServerAnswers.LAUNCH_SETTINGS with { TeamName = "Art", CanEdit = canEdit }));
}
