using Hasana.Application.Refusals;
using Hasana.Application.Rules;
using Hasana.RemoteService;

namespace Hasana.Application.ProjectTemplates;

/// <summary>
///     The Forms and Rules in project templates, which name the sections, Custom fields, Tags and Template roles of their template and do nothing there. Whoever may use a template reads its Rules and the
///     names of its Forms, and whoever works on the owning team's projects changes them, but no agent. Each change refuses with <see cref="Refusal.UnknownProjectTemplate" />,
///     <see cref="Refusal.UnknownTemplatePart" /> and <see cref="Refusal.ProjectTemplateChangeNotAllowed" />.
/// </summary>
[RemoteService]
public interface IProjectTemplatePartService
{
    /// <summary>The Forms, Rules and Task templates of a project template; refuses with <see cref="Refusal.UnknownProjectTemplate" />.</summary>
    Task<ProjectTemplateParts> GetPartsAsync(long templateId, CancellationToken cancellationToken);

    /// <summary>The Rules of a project template in their order; refuses with <see cref="Refusal.UnknownProjectTemplate" />.</summary>
    Task<ProjectRules> GetRulesAsync(long templateId, CancellationToken cancellationToken);

    /// <summary>Makes a Form with the questions a new one starts with, and answers its id; refuses with <see cref="Refusal.TooManyForms" /> too.</summary>
    Task<long> CreateFormAsync(NewTemplateFormForm form, CancellationToken cancellationToken);

    /// <summary>A Form to whoever may change it.</summary>
    Task<TemplateFormDetail> GetFormAsync(long partId, CancellationToken cancellationToken);

    /// <summary>
    ///     Replaces what a Form holds, and answers its new version. Refuses as saving a Form of a project does, with <see cref="Refusal.UnknownTemplateRole" />, and with
    ///     <see cref="Refusal.TemplatePartSavedMeanwhile" /> at another version than the one named.
    /// </summary>
    Task<int> SaveFormAsync(TemplateFormContentForm form, CancellationToken cancellationToken);

    /// <summary>Everything a Rule of a project template can name, and what the one with <paramref name="partId" /> names; null for a new one.</summary>
    Task<RuleChoices> GetRuleChoicesAsync(long templateId, long? partId, CancellationToken cancellationToken);

    /// <summary>
    ///     Makes a Rule, last and switched on, or replaces what one holds. Refuses as saving a Rule of a project does, <see cref="Refusal.UnknownRule" /> and <see cref="Refusal.RuleSavedMeanwhile" /> included,
    ///     and with <see cref="Refusal.UnknownTemplateRole" />.
    /// </summary>
    Task<SavedRule> SaveRuleAsync(TemplateRuleForm form, CancellationToken cancellationToken);

    /// <summary>Moves a Form or a Rule among those of its kind.</summary>
    Task MovePartAsync(MoveTemplatePartForm form, CancellationToken cancellationToken);

    /// <summary>Switches a Rule on or off for new projects, or sets whether opening a Form there offers it too; refuses with <see cref="Refusal.FormNotOfferable" /> for a Form that cannot be offered.</summary>
    Task SwitchPartAsync(TemplatePartSwitchForm form, CancellationToken cancellationToken);

    /// <summary>Deletes a Form or a Rule from its template, leaving the projects made from it as they are.</summary>
    Task DeletePartAsync(long partId, CancellationToken cancellationToken);
}
