using Hasana.Application.SignIn;
using Hasana.Server.Client.Components;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Pages;

/// <summary>A page for workspace admins, which reads its data only when the person signed in is one.</summary>
public abstract class AdminPageBase : ActingComponentBase
{
    /// <summary>The person signed in, as the shell passes them down.</summary>
    [CascadingParameter]
    protected SignedInPerson Person { get; set; } = null!;

    /// <summary>Whether the person signed in is a workspace admin, as far as Hasana last answered.</summary>
    protected bool IsForAdmin => Person.IsWorkspaceAdmin && Refusal != Application.Refusals.Refusal.NotWorkspaceAdmin;

    protected override Task OnInitializedAsync() => Person.IsWorkspaceAdmin ? LoadAsync() : Task.CompletedTask;

    protected sealed override Task ReadAsync(CancellationToken cancellationToken) => Person.IsWorkspaceAdmin ? ReadForAdminAsync(cancellationToken) : Task.CompletedTask;

    /// <summary>Reads the page's data for the workspace admin signed in.</summary>
    protected abstract Task ReadForAdminAsync(CancellationToken cancellationToken);
}
