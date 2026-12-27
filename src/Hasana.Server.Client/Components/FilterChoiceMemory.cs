using Hasana.Application.Filtering;

namespace Hasana.Server.Client.Components;

internal sealed class FilterChoiceMemory : IFilterChoiceMemory
{
    /// <summary>The key of the choices of every readable project.</summary>
    private const long EVERY_PROJECT = 0;

    private readonly Dictionary<long, FilterChoices> _kept = new();

    public FilterChoices? Of(long? projectId) => _kept.GetValueOrDefault(projectId ?? EVERY_PROJECT);

    public void Keep(long? projectId, FilterChoices choices) => _kept[projectId ?? EVERY_PROJECT] = choices;
}
