namespace Hasana.Application.Reading;

/// <summary>Reads what the steps of one request have in common, such as who the caller is, once for all of them.</summary>
public interface IReadSharing
{
    /// <summary>Runs <paramref name="steps" />, which share what they read. Within the steps of another it shares what those read.</summary>
    Task ShareAsync(Func<Task> steps);
}
