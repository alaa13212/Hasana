using Hasana.Application.Refusals;
using Hasana.Application.Tasks;

namespace Hasana.Server.Client.Tests;

/// <summary>An <see cref="ICustomFieldService" /> whose fields the test sets and whose changes it records.</summary>
internal sealed class StubCustomFieldService : ICustomFieldService
{
    /// <summary>What every change refuses with, or null to accept it.</summary>
    public Refusal? Refusal { get; set; }

    /// <summary>The fields of any project.</summary>
    public List<CustomFieldSummary> Fields { get; } = new();

    /// <summary>The fields offered for copying.</summary>
    public List<CloneableField> Cloneable { get; } = new();

    public List<SetFieldValueForm> Values { get; } = new();

    /// <summary>The fields created.</summary>
    public List<NewCustomFieldForm> Created { get; } = new();

    public List<CloneFieldForm> Cloned { get; } = new();

    public List<EditCustomFieldForm> Edits { get; } = new();

    public List<MoveCustomFieldForm> Moves { get; } = new();

    public List<FieldListingForm> Listings { get; } = new();

    public Task<IReadOnlyList<CustomFieldSummary>> GetProjectFieldsAsync(long projectId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<CustomFieldSummary>>(Fields.ToList());

    public Task<IReadOnlyList<CloneableField>> GetCloneableFieldsAsync(long projectId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<CloneableField>>(Cloneable.ToList());

    public Task<long> CreateCustomFieldAsync(NewCustomFieldForm form, CancellationToken cancellationToken)
    {
        RefuseIfSet();
        Created.Add(new NewCustomFieldForm { ProjectId = form.ProjectId, Name = form.Name, Kind = form.Kind, OptionNames = form.OptionNames });
        return Task.FromResult(1L);
    }

    public Task<long> CloneCustomFieldAsync(CloneFieldForm form, CancellationToken cancellationToken)
    {
        RefuseIfSet();
        Cloned.Add(new CloneFieldForm { ProjectId = form.ProjectId, FieldId = form.FieldId });
        return Task.FromResult(2L);
    }

    public Task EditCustomFieldAsync(EditCustomFieldForm form, CancellationToken cancellationToken)
    {
        RefuseIfSet();
        Edits.Add(new EditCustomFieldForm { FieldId = form.FieldId, Name = form.Name, Options = form.Options });
        return Task.CompletedTask;
    }

    public Task MoveCustomFieldAsync(MoveCustomFieldForm form, CancellationToken cancellationToken)
    {
        RefuseIfSet();
        Moves.Add(new MoveCustomFieldForm { FieldId = form.FieldId, Places = form.Places });
        return Task.CompletedTask;
    }

    public Task SetFieldListingAsync(FieldListingForm form, CancellationToken cancellationToken)
    {
        RefuseIfSet();
        Listings.Add(new FieldListingForm { FieldId = form.FieldId, IsListed = form.IsListed });
        return Task.CompletedTask;
    }

    public Task SetFieldValueAsync(SetFieldValueForm form, CancellationToken cancellationToken)
    {
        RefuseIfSet();
        Values.Add(new SetFieldValueForm { TaskId = form.TaskId, FieldId = form.FieldId, Text = form.Text, Number = form.Number, OptionId = form.OptionId });
        return Task.CompletedTask;
    }

    private void RefuseIfSet()
    {
        if (Refusal is { } refusal)
            throw new RefusedException(refusal);
    }
}
