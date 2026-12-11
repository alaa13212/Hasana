using Hasana.Application.Refusals;
using Hasana.Application.Tasks;

namespace Hasana.Server.Client.Tests;

/// <summary>An <see cref="ICustomFieldService" /> that records the values set.</summary>
internal sealed class StubCustomFieldService : ICustomFieldService
{
    /// <summary>What every change refuses with, or null to accept it.</summary>
    public Refusal? Refusal { get; set; }

    public List<SetFieldValueForm> Values { get; } = new();

    /// <summary>The fields created.</summary>
    public List<NewCustomFieldForm> Created { get; } = new();

    public Task<IReadOnlyList<CustomFieldSummary>> GetCustomFieldsAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<CustomFieldSummary>>([]);

    public Task<long> CreateCustomFieldAsync(NewCustomFieldForm form, CancellationToken cancellationToken)
    {
        if (Refusal is { } refusal)
            throw new RefusedException(refusal);

        Created.Add(new NewCustomFieldForm { Name = form.Name, Kind = form.Kind, OptionNames = form.OptionNames });
        return Task.FromResult(1L);
    }

    public Task SetFieldValueAsync(SetFieldValueForm form, CancellationToken cancellationToken)
    {
        if (Refusal is { } refusal)
            throw new RefusedException(refusal);

        Values.Add(new SetFieldValueForm { TaskId = form.TaskId, FieldId = form.FieldId, Text = form.Text, Number = form.Number, OptionId = form.OptionId });
        return Task.CompletedTask;
    }
}
