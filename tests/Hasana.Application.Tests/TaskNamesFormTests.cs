using System.Text.Json.Nodes;
using Hasana.Application.Tasks;
using Hasana.RemoteService;

namespace Hasana.Application.Tests;

public sealed class TaskNamesFormTests
{
    private static readonly DateOnly DUE = new(2026, 12, 1);

    [Fact]
    public void Quick_add_of_several_tasks_carries_every_other_answer_of_quick_add_of_one() =>
        AssertCarried(new QuickAddForm { ProjectId = 3, SectionId = 4, OwnDueDate = DUE, AssigneeId = 5, DueDate = DUE }, form => QuickAddManyForm.Of(form, ["Shade"]));

    [Fact]
    public void Adding_several_subtasks_carries_every_other_answer_of_adding_one() =>
        AssertCarried(new NewSubtaskForm { ParentId = 3, SectionId = 4, AssigneeId = 5, DueDate = new DateOnly(2026, 12, 9) }, form => NewSubtasksForm.Of(form, ["Shade"]));

    /// <summary>Checks that <paramref name="one" />, filled in but for its name, gives each answer to the form for several.</summary>
    private static void AssertCarried<TOne, TMany>(TOne one, Func<TOne, TMany> convert) where TMany : TaskNamesFormBase
    {
        JsonObject expected = Written(one);
        expected.Remove("name");
        Assert.All(typeof(TOne).GetProperties().Where(property => property.Name != "Name"),
            property => Assert.NotEqual(property.PropertyType.IsValueType ? Activator.CreateInstance(property.PropertyType) : null, property.GetValue(one)));

        TMany many = convert(one);
        JsonObject actual = Written(many);
        actual.Remove("names");

        Assert.Equal(expected.ToJsonString(), actual.ToJsonString());
        Assert.Equal(["Shade"], many.Names);
    }

    private static JsonObject Written<TForm>(TForm form) => JsonNode.Parse(RemoteJson.ToElement(form).GetRawText())!.AsObject();
}
