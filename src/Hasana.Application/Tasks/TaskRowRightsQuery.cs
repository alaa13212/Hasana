namespace Hasana.Application.Tasks;

/// <summary>What a list asks of its rows' rights: the tasks they show.</summary>
public sealed class TaskRowRightsQuery
{
    public List<long> TaskIds { get; set; } = [];
}
