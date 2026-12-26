namespace Hasana.Server.Client.Offline;

/// <summary>Reads one thing again and again outside a screen's own reads, a stored copy first when Hasana takes long and its late answer after it.</summary>
public sealed class LateReading
{
    private CopyReading? _last;

    /// <summary>Hands what <paramref name="read" /> is answered with to <paramref name="show" />; after a copy also the late answer once it comes, which it is told, unless this read again by then.</summary>
    public async Task ReadAsync<TResult>(Func<Task<TResult>> read, Func<TResult, bool, Task> show)
    {
        CopyReading reading = _last = CopyReading.Start();
        TResult answer = await read();
        reading.End();
        await show(answer, false);
        if (reading.IsAnswerLate)
            _ = ShowLateAsync(reading, show);
    }

    private async Task ShowLateAsync<TResult>(CopyReading reading, Func<TResult, bool, Task> show)
    {
        await reading.WhenAnsweredAsync();
        if (_last == reading && reading.FindLate<TResult>() is { } late)
            await show((await late).Value, true);
    }
}
