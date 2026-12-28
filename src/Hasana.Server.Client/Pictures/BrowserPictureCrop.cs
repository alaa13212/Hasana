using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Server.Client.Browser;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Hasana.Server.Client.Pictures;

/// <summary><see cref="IBrowserPictureCrop" /> over <c>js/pictureCrop.js</c>.</summary>
internal sealed class BrowserPictureCrop(IJSRuntime js) : IBrowserPictureCrop
{
    private const string MODULE = "./js/pictureCrop.js";
    private const string OPEN = "open";
    private const string DRAW = "draw";
    private const string CLEAR = "clear";

    private readonly ScriptModule _module = new(js, MODULE);

    public async Task<PickedPicture?> OpenAsync(ElementReference input, ElementReference stage)
    {
        Opened opened = await _module.TryCallAsync<Opened>(OPEN, input, stage, PersonPictureForm.SIZE_LIMIT) ?? new Opened();
        return opened.IsNothing ? null : new PickedPicture(RefusalOf(opened));
    }

    public Task<byte[]?> DrawAsync(ElementReference stage) => _module.TryCallAsync<byte[]>(DRAW, stage);

    public Task ClearAsync(ElementReference stage) => _module.TryCallAsync<bool>(CLEAR, stage);

    private static Refusal? RefusalOf(Opened opened)
    {
        if (opened.IsShown)
            return null;

        if (opened.IsSvg)
            return Refusal.SvgPersonPicture;

        return opened.IsTooLarge ? Refusal.PersonPictureTooLarge : Refusal.InvalidPersonPicture;
    }

    /// <summary>What the script made of a picked file; none of it when the file is no picture.</summary>
    private sealed record Opened(bool IsNothing = false, bool IsShown = false, bool IsSvg = false, bool IsTooLarge = false);
}
