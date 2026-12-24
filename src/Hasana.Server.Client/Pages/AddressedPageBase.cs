using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Localisation;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Pages;

/// <summary>A page about one item named by its address, which is read anew when the address names another.</summary>
public abstract class AddressedPageBase<TAddress> : ActingComponentBase where TAddress : struct, IEquatable<TAddress>
{
    private string? _toFocus;
    private TAddress? _shown;

    /// <summary>What the address names.</summary>
    protected abstract TAddress Address { get; }

    [Inject]
    protected IStringLocalizer<Strings> Localizer { get; set; } = null!;

    [Inject]
    private IBrowserElements Elements { get; set; } = null!;

    protected override async Task OnParametersSetAsync()
    {
        bool isOther = !Address.Equals(_shown);
        if (isOther)
        {
            _shown = Address;
            Forget();
        }

        await base.OnParametersSetAsync();
        if (isOther)
            await LoadAsync();
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        await base.OnAfterRenderAsync(firstRender);
        if (_toFocus is not { } elementId)
            return;

        _toFocus = null;
        await Elements.FocusAsync(elementId);
    }

    /// <summary>Forgets the item shown before the address named another.</summary>
    protected abstract void Forget();

    /// <summary>Gives focus to the element with this id once the page has rendered.</summary>
    protected void FocusOnceShown(string elementId) => _toFocus = elementId;
}
