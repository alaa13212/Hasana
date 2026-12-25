using Hasana.Application.Forms;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Domain.Extensions;
using Hasana.Domain.Forms;

namespace Hasana.Infrastructure.Extensions;

/// <summary>Checks the content a Form is given.</summary>
internal static class FormContentExtensions
{
    /// <summary>
    ///     Has the choices of <paramref name="content" /> that are linked to a Dropdown offer its options as they are now, and refuses questions, conditions and links that do not hold together or
    ///     name a Custom field or Tag that <paramref name="places" /> do not have.
    /// </summary>
    public static void RequireValid(this FormContentForm content, FormTaskPlaces places)
    {
        content.Follow(places.Fields);
        content.RequireSound();
        foreach (FormQuestionForm question in content.Questions.Where(question => question.CustomFieldId is not null))
        {
            CustomFieldSummary field = places.FieldOf(question) ?? throw new RefusedException(Refusal.UnknownField);
            if (field.Kind != question.Kind.FieldKind() || question.Options.Any(option => field.Options.All(item => item.Id != option.FieldOptionId)))
                throw new RefusedException(Refusal.InvalidFormQuestions);
        }

        HashSet<long> tagIds = places.Tags.Select(tag => tag.Id).ToHashSet();
        if (content.Questions.SelectMany(question => question.Options).Any(option => option.TagId is { } id && !tagIds.Contains(id)))
            throw new RefusedException(Refusal.UnknownTag);
    }

    /// <summary>Refuses questions, conditions and names of tasks in <paramref name="content" /> that do not hold together.</summary>
    public static void RequireSound(this FormContentForm content)
    {
        List<FormQuestionShape> shapes = content.Questions.Select(question => question.ToShape()).ToList();
        if (!Form.AreQuestionsValid(shapes, content.IsNamedByPattern) || (content.IsNamedByPattern && !content.HasValidNameParts))
            throw new RefusedException(Refusal.InvalidFormQuestions);

        if (!Form.AreConditionsValid(shapes))
            throw new RefusedException(Refusal.InvalidCondition);
    }

    /// <summary>The ids of the sections <paramref name="content" /> names, each once.</summary>
    public static long[] SectionIds(this FormContentForm content) => content.Questions.Where(question => question.IsSectionPicker).SelectMany(question => question.Options)
        .Select(option => option.SectionId).Append(content.SectionId).OfType<long>().Distinct().ToArray();
}
