using Hasana.Domain.Reviews;

namespace Hasana.Application.Reviews;

/// <summary>An Expected deliverable as its task shows it, with who is to approve it, null for nobody.</summary>
/// <param name="Name">Empty when it goes by the name of its kind.</param>
public sealed record ExpectedDeliverableView(long Id, string Name, string Note, DeliverableKindSummary? Kind, ExpectedApproverView? Approver)
{
    /// <summary>One not added yet, that holds nothing.</summary>
    public static ExpectedDeliverableView NEW { get; } = new(0, string.Empty, string.Empty, null, null);

    /// <summary>What it goes by.</summary>
    public ExpectedDeliverableName GoesBy => ExpectedDeliverableName.Of(Name, Kind is null ? null : (Kind.Name, Kind.Carries));

    /// <summary>What the asking side set on it.</summary>
    public ExpectedDeliverableValues Values => new(Kind?.Id, Name, Note, Approver?.Who);

    /// <summary>The view of <paramref name="expected" />, whose kind and approver are loaded.</summary>
    public static ExpectedDeliverableView From(ExpectedDeliverable expected) => new(expected.Id, expected.Name, expected.Note,
        expected.Kind is null ? null : DeliverableKindSummary.From(expected.Kind),
        ExpectedApproverView.Of(expected));

    /// <summary>The view as <paramref name="form" />, answered from <paramref name="options" />, makes it before the server answers.</summary>
    public ExpectedDeliverableView Changed(ExpectedDeliverableForm form, ExpectedDeliverableOptions options) => this with
    {
        Name = form.Name.Trim(),
        Note = form.Note.Trim(),
        Kind = form.KindId == Kind?.Id ? Kind : options.Kinds.Where(kind => kind.Id == form.KindId).Select(DeliverableKindSummary.From).FirstOrDefault(),
        Approver = form.Approver == Approver?.Who ? Approver : options.Find(form.Approver),
    };
}
