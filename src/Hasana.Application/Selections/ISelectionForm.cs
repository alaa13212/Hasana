namespace Hasana.Application.Selections;

/// <summary>What a change of a Selection asks, which every task it names then gets.</summary>
public interface ISelectionForm
{
    /// <summary>The ids of the tasks.</summary>
    List<long> TaskIds { get; set; }
}
