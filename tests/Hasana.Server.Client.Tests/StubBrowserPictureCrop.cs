using Hasana.Server.Client.Pictures;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Tests;

/// <summary>An <see cref="IBrowserPictureCrop" /> that answers the pick and the drawn part a test sets.</summary>
internal sealed class StubBrowserPictureCrop : IBrowserPictureCrop
{
    public PickedPicture? Picked { get; set; }

    public byte[]? Drawn { get; set; }

    /// <summary>How often the picture was taken off its stage.</summary>
    public int Clears { get; private set; }

    public Task<PickedPicture?> OpenAsync(ElementReference input, ElementReference stage) => Task.FromResult(Picked);

    public Task<byte[]?> DrawAsync(ElementReference stage) => Task.FromResult(Drawn);

    public Task ClearAsync(ElementReference stage)
    {
        Clears++;
        return Task.CompletedTask;
    }
}
