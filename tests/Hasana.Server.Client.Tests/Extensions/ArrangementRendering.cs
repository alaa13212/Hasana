using Bunit;
using Hasana.Application.Projects;
using Hasana.Server.Client.Components;

namespace Hasana.Server.Client.Tests.Extensions;

internal static class ArrangementRendering
{
    /// <summary>Shows <paramref name="detail" /> with changes that reach only the server.</summary>
    public static ComponentParameterCollectionBuilder<TView> Showing<TView>(this ComponentParameterCollectionBuilder<TView> parameters, ProjectDetail detail) where TView : TaskArrangementBase =>
        parameters.Add(view => view.Detail, detail).Add(view => view.Changes, new ShownWithChanges<ProjectDetail>(() => { }));
}
