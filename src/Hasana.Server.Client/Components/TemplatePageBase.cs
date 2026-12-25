using Hasana.Application.SignIn;
using Hasana.Application.Templates;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Components;

/// <summary>The page of one template, which knows who changed it last.</summary>
public abstract class TemplatePageBase<TTemplate> : LoadOnParametersComponentBase where TTemplate : class
{
    private TemplateChange? _described;

    /// <summary>The id of the template the page shows.</summary>
    [Parameter]
    public long TemplateId { get; set; }

    /// <summary>The template as it was last read; null until then.</summary>
    protected TTemplate? Template { get; private set; }

    [Inject]
    private TimeProvider Clock { get; set; } = null!;

    [CascadingParameter]
    private SignedInPerson? Me { get; set; }

    protected sealed override async Task ReadAsync(CancellationToken cancellationToken)
    {
        Template = await ReadTemplateAsync(cancellationToken);
        _described = null;
    }

    protected abstract Task<TTemplate> ReadTemplateAsync(CancellationToken cancellationToken);

    /// <summary>The last change of the template: <paramref name="read" />, as it was read, or a description saved here since.</summary>
    protected TemplateChange LatestOf(TemplateChange read) => _described ?? read;

    /// <summary>Has the person show as who changed the template last, now that a description of it was saved.</summary>
    protected void NoteChange() => _described = Me is { } me ? new TemplateChange(me.Name, Clock.GetUtcNow(), false) : null;
}
