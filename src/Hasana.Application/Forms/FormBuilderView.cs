using Hasana.Application.Changes;
using Hasana.Application.Extensions;
using Hasana.Application.Filtering;
using Hasana.Domain.Forms;
using Hasana.Domain.ProjectTemplates;

namespace Hasana.Application.Forms;

/// <summary>
///     A Form as whoever may change it edits it: the Markdown above its questions, the plain text shown after sending, its questions and headings in order, and the words a question for the
///     Requested date starts with.
/// </summary>
public sealed record FormBuilderView(long Id, FormProject Project, string Name, string Introduction, string AfterSending, FormAudience Audience, IReadOnlyList<FormQuestionView> Questions,
    string RequestedDateQuestion)
{
    /// <summary>What the Form's link names it by.</summary>
    public Guid LinkKey { get; init; }

    /// <summary>Whether anybody may send it.</summary>
    public bool IsOpen => Audience != FormAudience.Nobody;

    /// <summary>Whether the organisation lets Forms be opened to anyone.</summary>
    public bool CanOpenToAnyone { get; init; }

    /// <summary>Whether people without an account may add files; false on an install without a malware scanner, which takes only links from them.</summary>
    public bool CanTakeOutsideFiles { get; init; }

    /// <summary>How many times it was saved.</summary>
    public int Saves { get; init; }

    /// <summary>Who saved it last; null for a Form of a project template.</summary>
    public LastSave? LastSave { get; init; }

    /// <summary>How much of it people see at once.</summary>
    public FormPace Pace { get; init; }

    /// <summary>Whether the Form belongs to a project template.</summary>
    public bool IsInTemplate => Project.Id == ProjectTemplate.NEW_PROJECT_ID;

    /// <summary>How the Form asks someone without an account for their name.</summary>
    public ContactAsk NameAsk { get; init; }

    /// <summary>How the Form asks someone without an account for their email.</summary>
    public ContactAsk EmailAsk { get; init; }

    /// <summary>The words the question that names the task starts with.</summary>
    public string NameQuestion { get; init; } = string.Empty;

    /// <summary>Whether tasks are named by <see cref="NameParts" /> instead of by a question.</summary>
    public bool IsNamedByPattern { get; init; }

    /// <summary>The parts of the name of a Form named by them, in their order.</summary>
    public IReadOnlyList<FormNamePartView> NameParts { get; init; } = [];

    /// <summary>What the project has for answers to fill.</summary>
    public FormTaskPlaces Places { get; init; } = FormTaskPlaces.NONE;

    /// <summary>Where the tasks are sent.</summary>
    public FormTarget Target { get; init; }

    /// <summary>The name of the deleted team the Form sent to before nobody; null for none.</summary>
    public string? DeletedTeamName { get; init; }

    /// <summary>Whether the owning team offers the Form while it is open.</summary>
    public bool IsOffered { get; init; }

    /// <summary>Whether the owning team may offer the Form as it is saved.</summary>
    public bool CanBeOffered { get; init; }

    /// <summary>The id of the section the tasks go in when no answer picks one; null for none.</summary>
    public long? SectionId { get; init; }

    /// <summary>Whether the section the tasks went in was removed and none was chosen since.</summary>
    public bool HasLostSection { get; init; }

    /// <summary>The teams whose Intake the Form can send to, by name.</summary>
    public IReadOnlyList<FilterChoice> Teams { get; init; } = [];

    /// <summary>The Template roles of the project template the Form belongs to, in their order; empty for a Form of a project.</summary>
    public IReadOnlyList<FilterChoice> Roles { get; init; } = [];

    /// <summary>The name of the team whose Intake <paramref name="target" /> sends to.</summary>
    public string TeamNameOf(FormTarget target) => Teams.NameOf(target.TeamId) ?? Project.TeamName;

    /// <summary>What the Form of a project template belongs to and may name, with <paramref name="readout" />; its questions are left to its content.</summary>
    public static FormBuilderView From(TemplateFormReadout readout)
    {
        (ProjectTemplatePart part, ProjectTemplate template, FormTarget target) = readout;
        return new FormBuilderView(part.Id, FormProject.From(template), part.Name, string.Empty, string.Empty, FormAudience.Nobody, [], readout.Words.RequestedDateQuestion)
        {
            NameQuestion = readout.Words.NameQuestion,
            Places = readout.Places,
            Target = target,
            DeletedTeamName = readout.DeletedTeamName,
            IsOffered = part.IsOn,
            CanBeOffered = target.CanBeOffered,
            Teams = readout.Teams,
            Roles = template.Roles.OrderBy(role => role.Position).Select(FilterChoice.From).ToList(),
        };
    }

    /// <summary>The Form of <paramref name="readout" />, read with its project, team and who saved it last.</summary>
    public static FormBuilderView From(FormBuilderReadout readout)
    {
        Form form = readout.Form;
        return new FormBuilderView(form.Id, FormProject.From(form.Project), form.Name, readout.Introduction, form.AfterSending, form.Audience, FormQuestionView.LinkedListOf(form),
            readout.Words.RequestedDateQuestion)
        {
            LinkKey = form.LinkKey,
            Saves = form.Saves,
            LastSave = new LastSave(form.SavedBy.Name, form.SavedAt),
            Pace = form.Pace,
            CanOpenToAnyone = readout.CanOpenToAnyone,
            CanTakeOutsideFiles = readout.CanTakeOutsideFiles,
            NameAsk = form.NameAsk,
            EmailAsk = form.EmailAsk,
            NameQuestion = readout.Words.NameQuestion,
            IsNamedByPattern = form.IsNamedByPattern,
            NameParts = FormNamePartView.ListOf(form),
            Places = readout.Places,
            Target = form.Target,
            DeletedTeamName = form.DeletedTeam?.Name,
            IsOffered = form.IsOffered,
            CanBeOffered = form.CanBeOffered,
            SectionId = form.SectionId,
            HasLostSection = form.HasLostSection,
            Teams = readout.Teams,
        };
    }
}
