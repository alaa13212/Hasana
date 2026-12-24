using Hasana.Domain.Forms;

namespace Hasana.Application.Forms;

/// <summary>A part of the name a Form gives its tasks, with the id of the question whose answer it is; null for the other kinds.</summary>
public sealed record FormNamePartView(FormNamePartKind Kind, long? QuestionId = null)
{
    /// <summary>The parts of the name <paramref name="form" /> gives, in their order.</summary>
    public static IReadOnlyList<FormNamePartView> ListOf(Form form) => form.NameParts.OrderBy(part => part.Position).Select(part => new FormNamePartView(part.Kind, part.QuestionId)).ToList();
}
