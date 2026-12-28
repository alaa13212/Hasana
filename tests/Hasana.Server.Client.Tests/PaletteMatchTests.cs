using Hasana.Server.Client.Palette;

namespace Hasana.Server.Client.Tests;

public sealed class PaletteMatchTests
{
    [Fact]
    public void A_name_that_goes_on_after_twenty_words_is_no_whole_match_of_them()
    {
        string typed = string.Join(' ', Enumerable.Range(1, 20).Select(number => $"word{number}"));

        IReadOnlyList<PaletteEntry> found = PaletteMatch.Matching([Named($"{typed} and more"), Named(typed)], typed);

        Assert.Equal([typed, $"{typed} and more"], found.Select(entry => entry.Key));
    }

    private static PaletteEntry Named(string name) => new() { Key = name, Label = _ => { }, Names = [name] };
}
