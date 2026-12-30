using System.ComponentModel.DataAnnotations;
using System.Linq.Expressions;
using Hasana.Domain.Comments;
using Hasana.Domain.Deletion;
using Hasana.Domain.Extensions;
using Hasana.Domain.Names;
using Hasana.Domain.People;
using Hasana.Domain.Projects;
using Hasana.Domain.Search;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Forms;

/// <summary>A set of questions that belongs to one project and turns each submission into a task there, or puts it on a task its team is assigned.</summary>
[Index(nameof(ProjectId))]
[Index(nameof(LinkKey), IsUnique = true)]
public sealed class Form : DeletableBase, INamed, IWorkRecord, ISearchable
{
    public const int MAX_PER_PROJECT = 20;
    public const int MAX_QUESTIONS = 100;
    public const int MAX_INTRODUCTION_LENGTH = 20_000;
    public const int MAX_AFTER_SENDING_LENGTH = 2000;

    /// <summary>Whether a form is open and its project lets it take answers.</summary>
    public static readonly Expression<Func<Form, bool>> TAKING_ANSWERS = Project.IS_TAKING_FORM_ANSWERS.Of((Form form) => form.Project).And(form => form.Audience != FormAudience.Nobody);

    private static readonly Func<Form, bool> IS_TAKING_ANSWERS = TAKING_ANSWERS.Compile();

    /// <summary>Whether the owning team offers the form and it takes answers.</summary>
    public static readonly Expression<Func<Form, bool>> IS_OFFERED_AND_OPEN = TAKING_ANSWERS.And(form => form.IsOffered);

    public long Id { get; set; }

    public long ProjectId { get; set; }

    [StringLength(DisplayName.MAX_LENGTH)] public string Name { get; set; } = string.Empty;

    /// <summary>The Rich text above the questions as stored; empty for none.</summary>
    [StringLength(MAX_INTRODUCTION_LENGTH)] public string Introduction { get; private set; } = string.Empty;

    /// <summary>The plain text shown after sending; empty for none.</summary>
    [StringLength(MAX_AFTER_SENDING_LENGTH)] public string AfterSending { get; set; } = string.Empty;

    /// <summary>Who may send the form.</summary>
    public FormAudience Audience { get; set; }

    /// <summary>What the form's link names it by, which nobody can guess.</summary>
    public Guid LinkKey { get; private set; } = Guid.NewGuid();

    /// <summary>How much of the form people see at once as they fill it in.</summary>
    public FormPace Pace { get; set; }

    /// <summary>How the form asks someone without an account for their name.</summary>
    public ContactAsk NameAsk { get; set; }

    /// <summary>How the form asks someone without an account for their email.</summary>
    public ContactAsk EmailAsk { get; set; }

    /// <summary>Whether the team that owns the project shows the form as one of its request types while the form is open.</summary>
    public bool IsOffered { get; private set; }

    /// <summary>Whether tasks are named by <see cref="NameParts" /> instead of by the question that fills the name.</summary>
    public bool IsNamedByPattern { get; set; }

    /// <summary>Whether the tasks it makes are assigned to nobody.</summary>
    public bool IsAssigningNobody { get; private set; }

    /// <summary>The id of the other team whose Intake the tasks land in; null for the team that owns the project, and when they are assigned to nobody.</summary>
    public long? IntakeTeamId { get; private set; }

    /// <summary>The id of the deleted team the tasks went to before nobody, until a target is chosen again; null for none.</summary>
    public long? DeletedTeamId { get; private set; }

    /// <summary>The id of the section the tasks go in when no answer picks one; null for none.</summary>
    public long? SectionId { get; set; }

    /// <summary>Whether the section the tasks went in was removed, until one, or none, is chosen again.</summary>
    public bool HasLostSection { get; set; }

    /// <summary>How many times the form's texts, questions, target and the way it asks for a name and email were saved.</summary>
    public int Version { get; set; } = 1;

    /// <summary>How many times whoever may change the form saved it, making it included.</summary>
    public int Saves { get; private set; }

    /// <summary>The id of the person who saved the form last.</summary>
    public long SavedById { get; private set; }

    public DateTimeOffset SavedAt { get; private set; }

    /// <summary>The folded text of the name that search looks in.</summary>
    public string SearchText { get; private set; } = string.Empty;

    /// <summary>Whether the form is open and its project, which must be loaded, lets it take answers.</summary>
    public bool IsTakingAnswers => IS_TAKING_ANSWERS(this);

    /// <summary>Where the tasks are sent.</summary>
    public FormTarget Target => new(IntakeTeamId, IsAssigningNobody) { DeletedTeamId = DeletedTeamId };

    /// <summary>Whether the form sends to the Intake of the team that owns its project, which alone may offer it.</summary>
    public bool CanBeOffered => Target.CanBeOffered;

    public Project Project { get; set; } = null!;

    public Person SavedBy { get; set; } = null!;

    public Team? IntakeTeam { get; set; }

    public GoneTeam? DeletedTeam { get; set; }

    public Section? Section { get; set; }

    /// <summary>The questions and headings, by <see cref="FormQuestion.Position" />.</summary>
    public List<FormQuestion> Questions { get; set; } = new();

    /// <summary>The parts of the name of a Form named by them, by <see cref="FormNamePart.Position" />.</summary>
    public List<FormNamePart> NameParts { get; set; } = new();

    /// <summary>The forms that whoever has <paramref name="scope" /> finds by name: those taking answers that a team offers or whose project they may read.</summary>
    public static Expression<Func<Form, bool>> IsFoundBy(ReadScope scope) => TAKING_ANSWERS.And(scope.Projects.Of((Form form) => form.Project).Or(form => form.IsOffered));

    /// <summary>
    ///     Whether the reader of <paramref name="scope" /> may see the Form named: one of a project they may read, taking answers or not, or an Offered form that takes answers.
    /// </summary>
    public static Expression<Func<Form, bool>> IsNamedTo(ReadScope scope) => scope.Projects.Of((Form form) => form.Project).Or(IS_OFFERED_AND_OPEN);

    /// <summary>Folds the name into <see cref="SearchText" />.</summary>
    public void UpdateSearchText(IMarkdownText markdown) => SearchText = SearchFolding.Index(Name);

    /// <summary>Replaces the text above the questions.</summary>
    public void Introduce(StoredText introduction) => Introduction = introduction.Value;

    /// <summary>Has the owning team offer the form, unless it cannot be offered, or offer it no more.</summary>
    public void Offer(bool isOffered) => IsOffered = isOffered && CanBeOffered;

    /// <summary>
    ///     Sends tasks to <paramref name="target" /> from now on, and ends the offer of a form that leaves its own team's Intake; the team that owns the project, with
    ///     <paramref name="owningTeamId" />, is its own Intake however it is named.
    /// </summary>
    public void SendTo(FormTarget target, long owningTeamId)
    {
        IsAssigningNobody = target.IsNobody;
        IntakeTeamId = target.IsNobody || target.TeamId == owningTeamId ? null : target.TeamId;
        DeletedTeamId = target.IsNobody ? target.DeletedTeamId : null;
        Offer(IsOffered);
    }

    /// <summary>Records that the person with <paramref name="personId" /> saved the form at <paramref name="at" />.</summary>
    public void MarkSaved(long personId, DateTimeOffset at)
    {
        (SavedById, SavedAt) = (personId, at);
        Saves++;
    }

    /// <summary>Gives the form a new link; the one it had leads nowhere.</summary>
    public void ReplaceLink() => LinkKey = Guid.NewGuid();

    /// <summary>
    ///     Whether <paramref name="questions" /> suit a form: one required short text question for the task's name, or none when <paramref name="isNamedByPattern" />, at
    ///     most one date question for the Requested date, at most one that picks the section, headings that fill nothing and require nothing, and each option only once.
    /// </summary>
    public static bool AreQuestionsValid(IReadOnlyCollection<FormQuestionShape> questions, bool isNamedByPattern) =>
        questions.Count(question => question.Fills == FormAnswerPlace.Name) == (isNamedByPattern ? 0 : 1)
        && questions.Count(question => question.Fills == FormAnswerPlace.RequestedDate) <= 1
        && questions.Count(question => question.IsSectionPicker) <= 1
        && questions.All(question => question.IsValid)
        && questions.SelectMany(question => question.Options).GroupBy(option => option.Key).All(same => same.Count() == 1);

    /// <summary>Whether each of <paramref name="questions" />, in the order they are asked, that shows only for some options takes them from one question asked before it.</summary>
    public static bool AreConditionsValid(IReadOnlyList<FormQuestionShape> questions)
    {
        List<HashSet<Guid>> earlier = new();
        foreach (FormQuestionShape question in questions)
        {
            if (question.ShownFor.Count > 0 && !earlier.Any(options => options.IsSupersetOf(question.ShownFor)))
                return false;

            earlier.Add(question.Options.Select(option => option.Key).ToHashSet());
        }

        return true;
    }
}
