using System.Runtime.CompilerServices;
using Hasana.Domain.Projects;
using Hasana.Infrastructure.Projects;

namespace Hasana.Server.Apis.Tests;

/// <summary>Notes which test asks for a list that is read outside its request, so that <see cref="Reader" /> reads it for that test.</summary>
internal sealed class OwnProjectLists(ISharedProjectLists lists) : ISharedProjectLists
{
    private static readonly ConditionalWeakTable<Project, CallingTest> ASKED = new();

    public Task<ProjectListRows> ReadAsync(ProjectListKey key, Project project, CancellationToken cancellationToken)
    {
        if (CallingTest.Current is { } test)
            ASKED.AddOrUpdate(project, test);

        return lists.ReadAsync(key, project, cancellationToken);
    }

    /// <summary>Reads each list for the test that asked for it.</summary>
    internal sealed class Reader(IProjectListReader reader) : IProjectListReader
    {
        public async Task<ProjectListRows> ReadAsync(ProjectListSource source, CancellationToken cancellationToken)
        {
            if (CallingTest.Current is null && ASKED.TryGetValue(source.Project, out CallingTest? test))
                test.Enter();

            return await reader.ReadAsync(source, cancellationToken);
        }
    }
}
