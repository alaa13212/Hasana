using Hasana.Application.Extensions;
using Hasana.Application.Refusals;
using Hasana.Application.RichText;
using Hasana.Domain.Comments;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.RichText;

namespace Hasana.Infrastructure.Forms;

/// <summary>The description that an outcome of answers from outside gives the task, read before the task is made.</summary>
internal sealed class FormDescription
{
    private readonly FormOutcome _outcome;
    private readonly StoredText _text;

    /// <summary>The description of <paramref name="outcome" />, with no link to anything in Hasana; refuses with <see cref="Refusal.AnswersTooLong" /> one that is too long.</summary>
    public FormDescription(FormOutcome outcome, ParseWork work)
    {
        _outcome = outcome;
        _text = TextLimit.OF_FORM_ANSWERS.RequireFitting(outcome.ToDescription(markdown => markdown.ParseMarkdown(work)).WithoutHasanaLinks(work));
    }

    /// <summary>
    ///     The description of <paramref name="outcome" />, of the same answers to the same version of the Form; read again only when it writes other ones of them in the description, as
    ///     after a Custom field left the project's list.
    /// </summary>
    public StoredText TextFor(FormOutcome outcome, CancellationToken cancellationToken) =>
        outcome.Opening == _outcome.Opening && outcome.Written.SequenceEqual(_outcome.Written) ? _text : new FormDescription(outcome, ParseWork.FromOutside(cancellationToken))._text;
}
