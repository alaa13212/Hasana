using Hasana.Infrastructure.RichText;

namespace Hasana.Infrastructure.Tests;

public sealed class EarlierDescriptionTests
{
    [Theory]
    [InlineData("Call", "Call the phone", "Call the phone", "Call", true)]
    [InlineData("Call", "Call the phone", "Call a door", "Call me", false)]
    [InlineData("Call", "Call Ali 0501234567", "Call Ali on 0501234567", "Call me", true)]
    [InlineData("Call", "Call Phone: 0501234567", "Call Mobile: 0501234567", "Call me", true)]
    [InlineData("Call", "Call the phone now", "Call the phone later", "Call me", true)]
    [InlineData("Call", "Call Omar", "Please Call Omar today", "Call me", true)]
    [InlineData("Call", "Call the phone", "Call the phone", "Call at the old phone", false)]
    [InlineData("See the door", "See the door the phone", "See the door the phone", "See door the phone", false)]
    [InlineData("One two three", "three One two", "three One two", "One", false)]
    public void Only_added_words_that_still_stood_are_lost(string before, string after, string previous, string next, bool isLost) =>
        Assert.Equal(isLost, new EarlierDescription { WriterId = 1, Version = 1, Before = before, After = after }.IsLostBetween(previous, next, CancellationToken.None));
}
