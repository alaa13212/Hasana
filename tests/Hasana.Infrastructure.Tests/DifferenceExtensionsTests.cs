using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.Tests;

public sealed class DifferenceExtensionsTests
{
    [Fact]
    public void The_steps_turn_the_first_list_into_the_second_for_any_two_lists()
    {
        Random random = new(7);
        for (int round = 0; round < 300; round++)
        {
            int[] before = Enumerable.Range(0, random.Next(0, 25)).Select(_ => random.Next(0, 6)).ToArray();
            int[] after = Enumerable.Range(0, random.Next(0, 25)).Select(_ => random.Next(0, 6)).ToArray();

            IReadOnlyList<ListEdit> script = before.EditsTo(after, CancellationToken.None);

            List<int> rebuilt = script.Where(edit => edit.Kind != ListEditKind.Remove).Select(edit => edit.Kind == ListEditKind.Add ? after[edit.Index] : before[edit.Index]).ToList();
            Assert.Equal(after, rebuilt);
            Assert.Equal(before, script.Where(edit => edit.Kind != ListEditKind.Add).Select(edit => before[edit.Index]));
        }
    }

    [Fact]
    public void A_search_that_is_cancelled_stops()
    {
        int[] before = Enumerable.Range(0, 3_000).Select(number => number * 2).ToArray();
        int[] after = Enumerable.Range(0, 3_000).Select(number => number * 2 + 1).ToArray();
        using CancellationTokenSource cancelled = new();
        cancelled.Cancel();

        Assert.Throws<OperationCanceledException>(() => before.EditsTo(after, cancelled.Token));
    }
}
