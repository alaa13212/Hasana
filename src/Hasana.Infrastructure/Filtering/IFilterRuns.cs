namespace Hasana.Infrastructure.Filtering;

/// <summary>Readies a filter to be run.</summary>
internal interface IFilterRuns
{
    /// <summary>Marks the conditions of the filter of <paramref name="request" /> that name something gone or that its reader may not read, unless they are marked already, and gives what each of them is read against.</summary>
    Task<FilterRun> StartAsync(FilterRequest request, CancellationToken cancellationToken);
}
