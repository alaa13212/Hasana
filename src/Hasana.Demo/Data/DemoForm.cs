using Hasana.Domain.Forms;

// ReSharper disable UnusedAutoPropertyAccessor.Global -- the demo data file sets these properties, not this code.

namespace Hasana.Demo.Data;

/// <summary>A Form of a project; the tasks sent through it name it by <paramref name="Key" />.</summary>
internal sealed record DemoForm(string Key, string Name)
{
    public string Introduction { get; init; } = string.Empty;
    public string AfterSending { get; init; } = string.Empty;
    public FormAudience Audience { get; init; } = FormAudience.Organisation;
    public bool IsOffered { get; init; }

    /// <summary>The section its tasks go in; null for none.</summary>
    public string? Section { get; init; }

    public IReadOnlyList<DemoQuestion> Questions { get; init; } = [];
}

/// <summary>A question of a Form.</summary>
/// <param name="Field">The project's custom field the answer fills; null for none.</param>
/// <param name="Options">What a choice offers, unless the field says it.</param>
internal sealed record DemoQuestion(string Label, FormQuestionKind Kind, bool IsRequired = false, FormAnswerPlace Fills = FormAnswerPlace.Unlinked, string? Field = null, IReadOnlyList<string>? Options = null)
{
    public string Help { get; init; } = string.Empty;

    /// <summary>The option of the earlier question <see cref="After" /> that shows this one.</summary>
    public string? ShownFor { get; init; }

    public string? After { get; init; }
}
