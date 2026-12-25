using Hasana.Application.Forms;
using Hasana.Domain.Forms;
using Microsoft.AspNetCore.Components.Forms;

namespace Hasana.Server.Client.Forms;

/// <summary>What a Form that asks one question at a time shows at once: a question with the headings above it, or the name or email of someone without an account.</summary>
/// <param name="FocusId">The id of the element that takes the focus; null for headings alone.</param>
internal sealed record FormStep(string? FocusId, IReadOnlyList<QuestionAnswer> Answers)
{
    private static readonly IReadOnlyList<(string Field, Func<SenderContact, ContactAsk> AskOf)> CONTACT_FIELDS =
        [(nameof(SenderContact.Name), contact => contact.NameAsk), (nameof(SenderContact.Email), contact => contact.EmailAsk)];

    /// <summary>The property of <see cref="SenderContact" /> it asks for; null for a question.</summary>
    public string? ContactField { get; private init; }

    /// <summary>The steps of <paramref name="filling" /> as it is answered now, after those that ask for <paramref name="contact" />.</summary>
    public static List<FormStep> ListOf(FormFilling filling, SenderContact? contact)
    {
        List<FormStep> steps = contact is null ? [] : CONTACT_FIELDS.Where(item => item.AskOf(contact) != ContactAsk.NotAsked).Select(item => new FormStep(IdOf(item.Field), []) { ContactField = item.Field }).ToList();
        List<QuestionAnswer> headings = new();
        foreach (QuestionAnswer answer in filling.Answers.Where(answer => answer.IsShown))
        {
            if (answer.Question.Kind == FormQuestionKind.Heading)
            {
                headings.Add(answer);
                continue;
            }

            steps.Add(new FormStep(QuestionField.IdOf(answer), [.. headings, answer]));
            headings.Clear();
        }

        if (headings.Count > 0)
            steps.Add(new FormStep(null, [.. headings]));

        return steps;
    }

    /// <summary>The id of the field for the property <paramref name="contactField" /> of <see cref="SenderContact" />.</summary>
    public static string IdOf(string contactField) => contactField == nameof(SenderContact.Name) ? "sender-name" : "sender-email";

    /// <summary>Whether <paramref name="field" /> is answered here.</summary>
    public bool Holds(FieldIdentifier field) => field.Model is SenderContact ? field.FieldName == ContactField : Answers.Contains(field.Model);

    /// <summary>Whether anything is answered here, <paramref name="contact" /> being who fills the Form in.</summary>
    public bool IsGiven(SenderContact? contact) => ContactField switch
    {
        null => Answers.Any(answer => answer.IsFilled),
        nameof(SenderContact.Name) => contact is { Name.Length: > 0 },
        _ => contact is { Email.Length: > 0 },
    };
}
