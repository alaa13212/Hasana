using System.Linq.Expressions;
using Hasana.Application.Attachments;
using Hasana.Domain.Attachments;

namespace Hasana.Infrastructure.Attachments;

/// <summary>What Text pictures belong to by the text that shows them: one goal, Form, project, project template or Task template.</summary>
internal sealed record TextOwner
{
    public long? GoalId { get; private init; }

    public long? FormId { get; private init; }

    public long? ProjectId { get; private init; }

    /// <summary>The project template, by its description or the introduction of a Form in it.</summary>
    public long? ProjectTemplateId { get; private init; }

    /// <summary>The Task template, by the description of one of its tasks.</summary>
    public long? TaskTemplateId { get; private init; }

    /// <summary>Whether an attachment is a Text picture of this owner.</summary>
    public Expression<Func<Attachment, bool>> HasPicture => picture => picture.IsTextPicture && picture.GoalId == GoalId && picture.FormId == FormId && picture.ProjectId == ProjectId
                                                                       && picture.ProjectTemplateId == ProjectTemplateId && picture.TaskTemplateId == TaskTemplateId;

    /// <summary>Whether an attachment is on what this owner is, as a Text picture or otherwise, for whoever may read that.</summary>
    public Expression<Func<Attachment, bool>> Holds => file => (file.IsTextPicture || !file.IsDraft) && file.GoalId == GoalId && file.FormId == FormId && file.ProjectId == ProjectId
                                                               && file.ProjectTemplateId == ProjectTemplateId && file.TaskTemplateId == TaskTemplateId;

    public static TextOwner Goal(long id) => new() { GoalId = id };

    public static TextOwner Form(long id) => new() { FormId = id };

    public static TextOwner Project(long id) => new() { ProjectId = id };

    public static TextOwner ProjectTemplate(long id) => new() { ProjectTemplateId = id };

    public static TextOwner TaskTemplate(long id) => new() { TaskTemplateId = id };

    /// <summary>What <paramref name="picture" />, a Text picture, belongs to.</summary>
    public static TextOwner Of(Attachment picture) => new()
    {
        GoalId = picture.GoalId,
        FormId = picture.FormId,
        ProjectId = picture.ProjectId,
        ProjectTemplateId = picture.ProjectTemplateId,
        TaskTemplateId = picture.TaskTemplateId,
    };

    /// <summary>What a Text picture added to <paramref name="place" /> belongs to.</summary>
    public static TextOwner Of(AttachmentPlace place) => new() { GoalId = place.GoalId, FormId = place.FormId, ProjectTemplateId = place.ProjectTemplateId, TaskTemplateId = place.TaskTemplateId };

    /// <summary>Makes <paramref name="picture" />, on nothing yet, a Text picture of this owner.</summary>
    public void Take(Attachment picture)
    {
        picture.IsTextPicture = true;
        (picture.GoalId, picture.FormId, picture.ProjectId, picture.ProjectTemplateId, picture.TaskTemplateId) = (GoalId, FormId, ProjectId, ProjectTemplateId, TaskTemplateId);
    }
}
