using Hasana.Application.Refusals;
using Hasana.Application.Validation;

namespace Hasana.Application.WizardRounds;

/// <summary>Who is asked to answer a Wizard round, and who no longer is.</summary>
public sealed class WizardAskForm
{
    /// <summary>The most people one form names or takes away.</summary>
    public const int MAX_PEOPLE = 200;

    /// <summary>The id of the attachment that is the round.</summary>
    public long AttachmentId { get; set; }

    /// <summary>The ids of the people asked besides those who are already.</summary>
    [MaxCount(Refusal.TooManyPeopleAsked, MAX_PEOPLE)]
    public List<long> PersonIds { get; set; } = [];

    /// <summary>The ids of the people no longer asked.</summary>
    [MaxCount(Refusal.TooManyPeopleAsked, MAX_PEOPLE)]
    public List<long> RemovedPersonIds { get; set; } = [];
}
