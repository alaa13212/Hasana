using Hasana.Server.Client.Components;

namespace Hasana.Server.Client.Tests.Extensions;

/// <summary>What a page read, for a component that shows it with the person's changes.</summary>
internal static class ShownExtensions
{
    public static ShownWithChanges<T> Shown<T>(this T read) where T : class
    {
        ShownWithChanges<T> shown = new(() => { });
        Task reading = shown.ReadAsync(() => Task.FromResult(read));
        Assert.True(reading.IsCompletedSuccessfully);
        return shown;
    }
}
