namespace Hasana.Domain.Projects;

/// <summary>A decision a Recorded decision can supersede: another Recorded decision or a task's Decision request.</summary>
public interface ISupersedable
{
    /// <summary>The Recorded decisions that supersede it; it is superseded while one of them is not withdrawn.</summary>
    List<SupersededDecision> SupersededBy { get; }
}
