using Hasana.Application.Forms;

namespace Hasana.Application.Tests;

public sealed class SendingSumTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(4711)]
    [InlineData(SendingSum.NUMBERS - 1)]
    public async Task The_browser_finds_the_answer_wherever_it_lies(int number)
    {
        SumAnswer answer = new("seal", number);

        Assert.Equal(answer, await SendingSum.From("salt", answer).SolveAsync());
    }

    [Fact]
    public async Task A_sum_without_an_answer_ends() =>
        await Assert.ThrowsAsync<InvalidOperationException>(() => new SendingSum("salt", "nothing", "seal").SolveAsync());
}
