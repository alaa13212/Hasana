using Hasana.Application.Filtering;

namespace Hasana.Server.Client.Components;

/// <summary>The choices filters offered last, kept while Hasana is open.</summary>
public interface IFilterChoiceMemory
{
    /// <summary>The choices last kept for the project with <paramref name="projectId" />, or for every readable one for null; null when none were.</summary>
    FilterChoices? Of(long? projectId);

    /// <summary>Keeps <paramref name="choices" /> for the project with <paramref name="projectId" />, or for every readable one for null.</summary>
    void Keep(long? projectId, FilterChoices choices);
}
