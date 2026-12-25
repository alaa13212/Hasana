using Hasana.Domain.Attachments;
using Hasana.Infrastructure.Attachments;

namespace Hasana.Infrastructure.Tests;

public sealed class SeparatedValuesTests
{
    private const int MEGABYTE = 1024 * 1024;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void Reading_a_row_of_endless_values_stops_at_the_limit()
    {
        string text = string.Concat(Enumerable.Repeat("a,", 5 * MEGABYTE));
        long before = GC.GetAllocatedBytesForCurrentThread();

        Assert.Null(SeparatedValues.Read(text, TableLimits.VIEWER, Ct));

        Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 0, 40 * MEGABYTE);
    }

    [Theory]
    [InlineData("a,b\n1,2", 2, 4, true)]
    [InlineData("a,b\n1,2", 1, 4, false)]
    [InlineData("a,b\n1,2", 2, 3, false)]
    [InlineData("a,b,c\n1", 2, 5, false)]
    public void A_table_is_read_up_to_its_limits(string text, int rows, int cells, bool isRead) =>
        Assert.Equal(isRead, SeparatedValues.Read(text, new TableLimits(rows, cells), Ct) is not null);
}
