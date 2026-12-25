using System.Text.Json;
using Hasana.Application.Forms;
using Hasana.Domain.Drafts;
using Hasana.RemoteService;

namespace Hasana.Infrastructure.Extensions;

/// <summary>Finds drafts, and reads what they hold.</summary>
internal static class DraftQueryExtensions
{
    /// <summary>The one draft of <paramref name="authorId" /> on the task with <paramref name="taskId" />.</summary>
    public static IQueryable<Draft> Of(this IQueryable<Draft> drafts, long authorId, long taskId) =>
        drafts.Where(draft => draft.AuthorId == authorId && draft.TaskId == taskId);

    /// <summary>The one draft of <paramref name="authorId" /> of the form with <paramref name="formId" />.</summary>
    public static IQueryable<Draft> OfForm(this IQueryable<Draft> drafts, long authorId, long formId) =>
        drafts.Where(draft => draft.AuthorId == authorId && draft.FormId == formId);

    /// <summary>The answers to a form that <paramref name="draft" /> holds; none for a comment.</summary>
    public static IReadOnlyList<SubmittedAnswer> ReadAnswers(this Draft draft) => draft.Answers is { } answers ? JsonSerializer.Deserialize<List<SubmittedAnswer>>(answers, RemoteJson.OPTIONS)! : [];
}
