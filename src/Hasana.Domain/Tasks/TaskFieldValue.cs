using System.ComponentModel.DataAnnotations;
using Hasana.Domain.Search;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Tasks;

/// <summary>A task's value for one custom field; only the property of the field's kind is set.</summary>
[PrimaryKey(nameof(TaskId), nameof(CustomFieldId))]
[Index(nameof(CustomFieldId))]
public sealed class TaskFieldValue : ITaskScoped, ISearchable, IFieldAnswer
{
    public long TaskId { get; set; }

    public long CustomFieldId { get; set; }

    [StringLength(CustomField.MAX_TEXT_LENGTH)] public string? Text { get; set; }

    public decimal? Number { get; set; }

    /// <summary>The id of the chosen option of a Dropdown field.</summary>
    public long? OptionId { get; set; }

    /// <summary>The folded text of the row that search looks in.</summary>
    public string SearchText { get; set; } = string.Empty;

    public TaskItem Task { get; set; } = null!;

    public CustomField CustomField { get; set; } = null!;

    public CustomFieldOption? Option { get; set; }

    /// <summary>The value <paramref name="answer" /> gives the Custom field with <paramref name="customFieldId" />, on no task yet.</summary>
    public static TaskFieldValue From(long customFieldId, FieldAnswer answer) => new() { CustomFieldId = customFieldId, Text = answer.Text, Number = answer.Number, OptionId = answer.OptionId };

    /// <summary>Folds the text into <see cref="SearchText" />.</summary>
    public void UpdateSearchText(IMarkdownText markdown) => SearchText = SearchFolding.Index(Text);
}
