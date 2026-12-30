using Hasana.Domain.Search;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Tasks;

/// <summary>A task's value for one custom field; only the property of the field's kind is set.</summary>
[PrimaryKey(nameof(TaskId), nameof(CustomFieldId))]
[Index(nameof(CustomFieldId))]
public sealed class TaskFieldValue : FieldValueBase, ITaskScoped, ISearchable
{
    public long TaskId { get; set; }

    /// <summary>The folded text of the row that search looks in.</summary>
    public string SearchText { get; set; } = string.Empty;

    public TaskItem Task { get; set; } = null!;

    /// <summary>The value <paramref name="answer" /> gives the Custom field with <paramref name="customFieldId" />, on no task yet.</summary>
    public static TaskFieldValue From(long customFieldId, IFieldAnswer answer)
    {
        TaskFieldValue value = new() { CustomFieldId = customFieldId };
        value.Set(answer);
        return value;
    }

    /// <summary>Folds the text into <see cref="SearchText" />.</summary>
    public void UpdateSearchText(IMarkdownText markdown) => SearchText = SearchFolding.Index(Text);
}
