using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Navigation;

/// <summary><see cref="IPageInView" /> kept while the app is open.</summary>
internal sealed class PageInView(NavigationManager navigation) : IPageInView
{
    private INewTaskPlace? _place;
    private bool _isTaskBegun;

    public IOpenProject? Project { get; private set; }

    public void Follow(IOpenProject project) => Project = project;

    public void Leave(IOpenProject project)
    {
        if (Project == project)
            Project = null;
    }

    public void Follow(INewTaskPlace place) => _place = place;

    public void Leave(INewTaskPlace place)
    {
        if (_place == place)
            _place = null;
    }

    public Task BeginTaskAsync()
    {
        if (_place is not null)
            return _place.BeginTaskAsync();

        _isTaskBegun = true;
        navigation.NavigateTo(MyTasksPage.ROUTE);
        return Task.CompletedTask;
    }

    public Task BeginTaskAsync(string name) => _place is null ? BeginTaskAsync() : _place.BeginTaskAsync(name);

    public long? ProjectOf(long taskId) => _place?.ProjectOf(taskId);

    public bool TakeBegunTask()
    {
        bool isBegun = _isTaskBegun;
        _isTaskBegun = false;
        return isBegun;
    }
}
