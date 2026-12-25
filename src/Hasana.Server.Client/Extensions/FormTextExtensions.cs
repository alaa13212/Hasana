using System.Globalization;
using Hasana.Application.Extensions;
using Hasana.Application.Forms;
using Hasana.Application.Tasks;
using Hasana.Domain.Extensions;
using Hasana.Domain.Forms;
using Hasana.Server.Client.Localisation;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Extensions;

/// <summary>The words that name the questions and options of a Form, tell what an answer is held to and which team needs a Form.</summary>
internal static class FormTextExtensions
{
    /// <summary>The words of <paramref name="question" />, or that it has none yet.</summary>
    public static string QuestionName(this IStringLocalizer<Strings> localizer, FormQuestionForm question)
    {
        if (!string.IsNullOrWhiteSpace(question.Label))
            return question.Label;

        return localizer[question.Kind == FormQuestionKind.Heading ? "HeadingWithoutWords" : "QuestionWithoutWords"];
    }

    /// <summary>The note beside the team with <paramref name="teamId" /> when it is one of <paramref name="teams" /> that takes the task only through a Form; null for any other.</summary>
    public static string? NeedsFormNote(this IStringLocalizer<Strings> localizer, IEnumerable<TeamChoice> teams, long? teamId) =>
        teams.Any(team => team.Id == teamId && team.IsFormRequired) ? localizer["NeedsForm"].Value : null;

    /// <summary>Whom the tasks of <paramref name="form" /> are assigned to when it sends them to <paramref name="target" />.</summary>
    public static string TargetName(this IStringLocalizer<Strings> localizer, FormTarget target, FormBuilderView form) => target switch
    {
        { IsNobody: true } => localizer["NobodyYet"],
        { RoleId: { } roleId } => localizer.OptionText(new OptionWords("IntakeOfRole", form.Roles.NameOf(roleId) ?? localizer["RuleSomethingRemoved"])),
        { TeamId: null } when form.IsInTemplate => localizer["IntakeOfProjectTeam"],
        _ => localizer.OptionText(new OptionWords("IntakeOf", form.TeamNameOf(target))),
    };

    /// <summary>What <paramref name="part" /> of the name puts into it: the answer to a question of <paramref name="content" />, or the name of the sender or the Form.</summary>
    public static string NamePart(this IStringLocalizer<Strings> localizer, FormContentForm content, FormNamePartForm part) => part.Kind switch
    {
        FormNamePartKind.Answer => content.Questions.Find(item => item.Key == part.Question) is { } question ? localizer.QuestionName(question) : string.Empty,
        FormNamePartKind.Sender => localizer["NamePartSender"],
        FormNamePartKind.FormName => localizer["FormName"],
        _ => throw new ArgumentOutOfRangeException(nameof(part), part.Kind, null),
    };

    /// <summary>The words of <paramref name="option" />, in the language of the page for yes and no.</summary>
    public static string OptionName(this IStringLocalizer<Strings> localizer, FormOptionView option) => option.IsYes is { } isYes ? localizer.YesOrNo(isYes) : option.Name;

    /// <summary>The names of the options of <paramref name="question" /> with the keys <paramref name="keys" />, one without words told by its number.</summary>
    public static IReadOnlyList<string> OptionNames(this IStringLocalizer<Strings> localizer, FormQuestionForm question, IReadOnlyList<Guid> keys) => question.Options
        .Select((option, place) => (option.Key, Name: localizer.OptionName(option, place + 1)))
        .Where(option => keys.Contains(option.Key))
        .Select(option => option.Name)
        .ToList();

    /// <summary>What <paramref name="limits" /> hold an answer to, as one line; empty for nothing.</summary>
    public static string LimitsOf(this IStringLocalizer<Strings> localizer, FormAnswerLimits limits)
    {
        List<string> words = new();
        if (limits is { MinNumber: { } from, MaxNumber: { } to })
            words.Add(localizer["AnswerBetween", Written(from).Isolated(), Written(to).Isolated()]);
        else if (limits.MinNumber is { } min)
            words.Add(localizer["AnswerAtLeast", Written(min).Isolated()]);
        else if (limits.MaxNumber is { } max)
            words.Add(localizer["AnswerAtMost", Written(max).Isolated()]);

        if (limits.IsWholeNumber)
            words.Add(localizer["WholeNumbersOnly"]);

        if (limits.MaxCharacters is { } characters)
            words.Add(localizer["AnswerMostCharacters", Written(characters).Isolated()]);

        return localizer.ListOfWords(words);
    }

    private static string OptionName(this IStringLocalizer<Strings> localizer, FormOptionForm option, int number)
    {
        if (option.IsYes is { } isYes)
            return localizer.YesOrNo(isYes);

        return string.IsNullOrWhiteSpace(option.Name) ? localizer["FieldOptionNumber", number] : option.Name;
    }

    private static string YesOrNo(this IStringLocalizer<Strings> localizer, bool isYes) => localizer[isYes ? "AnswerYes" : "AnswerNo"];

    private static string Written(decimal number) => number.ToGroupedString(CultureInfo.CurrentCulture);
}
