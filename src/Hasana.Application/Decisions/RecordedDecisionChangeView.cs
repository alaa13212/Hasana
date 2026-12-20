using Hasana.Application.People;
using Hasana.Domain.Projects;

namespace Hasana.Application.Decisions;

/// <summary>An entry of a Recorded decision's history, with what an edit changed from; the <c>From</c> parts are null for any other entry.</summary>
/// <param name="FromWhyHtml">Why before an edit, as HTML with mentions named for the reader.</param>
/// <param name="FromDeciders">The names of who decided before an edit.</param>
public sealed record RecordedDecisionChangeView(
    long Id,
    RecordedDecisionChangeKind Kind,
    PersonSummary Actor,
    DateTimeOffset At,
    string? FromWhat = null,
    string? FromWhyHtml = null,
    DateOnly? FromDecidedOn = null,
    IReadOnlyList<string>? FromDeciders = null,
    string? AttachmentName = null);
