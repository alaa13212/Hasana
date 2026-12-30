using Hasana.Domain.Tasks;

namespace Hasana.Application.Tasks;

/// <summary>The next copy that closing a task which repeats made of it.</summary>
/// <param name="DueDate">The Due date of the copy.</param>
public sealed record NextCopy(DateOnly DueDate)
{
    /// <summary>The path of the page that shows the copy, which starts with a slash; null when the reader may not read the copy, and for the copies a change of a Selection made.</summary>
    public string? Path { get; init; }

    /// <summary>What <paramref name="copy" />, which <paramref name="path" /> leads to, tells of itself.</summary>
    public static NextCopy From(TaskItem copy, string? path) => new(copy.DueDate!.Value) { Path = path };
}
