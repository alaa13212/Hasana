using Hasana.Domain.Extensions;

namespace Hasana.Domain.Tests;

public sealed class StreamExtensionsTests
{
    private const int LENGTH = 1024 * 1024;

    [Theory]
    [InlineData(LENGTH, true)]
    [InlineData(LENGTH + 1, false)]
    public async Task What_a_stream_holds_is_read_in_place_up_to_the_limit(int length, bool isRead)
    {
        byte[] content = new byte[length];
        Random.Shared.NextBytes(content);
        using MemoryStream stream = new(content);

        ReadOnlyMemory<byte>? read = await stream.ReadInPlaceWithinAsync(LENGTH, TestContext.Current.CancellationToken);

        Assert.Equal(isRead ? content : null, read?.ToArray());
    }

    [Fact]
    public void Reading_in_place_keeps_one_copy_of_what_a_stream_holds()
    {
        using MemoryStream stream = new(new byte[LENGTH]);
        long before = GC.GetAllocatedBytesForCurrentThread();

        Task<ReadOnlyMemory<byte>?> read = stream.ReadInPlaceWithinAsync(LENGTH, TestContext.Current.CancellationToken);

        Assert.True(read.IsCompletedSuccessfully);
        Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, LENGTH, LENGTH * 3 / 2);
    }
}
