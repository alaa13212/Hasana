using Hasana.Domain.Templates;

namespace Hasana.Infrastructure.RichText;

/// <summary>Writes the history of the descriptions of templates.</summary>
internal interface ITemplateDescriptionHistory
{
    /// <summary>
    ///     Adds the change of the caller, saved with the next save: folded into their latest one when they made it within five minutes of that one's first save, which an edit
    ///     back to its start removes. Answers the change; null for one removed.
    /// </summary>
    Task<TemplateDescriptionChange?> RecordAsync(TemplateDescriptionEdit edit, CancellationToken cancellationToken);
}
