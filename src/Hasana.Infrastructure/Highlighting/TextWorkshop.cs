using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.Highlighting;

internal sealed class TextWorkshop(ILogger<TextWorkshop> logger) : ITextWorkshop
{
    /// <summary>How many texts are worked on at once.</summary>
    private const int PLACES = 3;

    private const int STACK_BYTES = 16 * 1024 * 1024;
    private const string THREAD_NAME = "Hasana text";

    /// <summary>How long loading the languages of a text may take, before the time for the work on it starts.</summary>
    private static readonly TimeSpan LOAD_LIMIT = TimeSpan.FromSeconds(10);

    private readonly ConcurrentBag<CodeHighlighter> _highlighters = new();
    private readonly SemaphoreSlim _places = new(PLACES);

    public async Task<T?> TryRunAsync<T>(TextWork<T> work, CancellationToken cancellationToken) where T : class
    {
        CancellationTokenSource time = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        CancellationToken stop = time.Token;
        time.CancelAfter(work.Limit);
        try
        {
            await _places.WaitAsync(stop);
            time.CancelAfter(LOAD_LIMIT);
            return await Start(work, time).WaitAsync(stop);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("Text workshop: a text was not worked through within {Limit}, so it shows without colours or formatting.", work.Limit);
            return null;
        }
    }

    /// <summary>Starts <paramref name="work" /> on a thread that holds one of the places until it ends.</summary>
    private Task<T?> Start<T>(TextWork<T> work, CancellationTokenSource time) where T : class
    {
        Task<T?> answer = new(() => Work(work, time));
        Thread thread = new(() => answer.RunSynchronously(TaskScheduler.Default), STACK_BYTES)
        {
            IsBackground = true,
            Name = THREAD_NAME,
            Priority = ThreadPriority.BelowNormal,
        };
        thread.Start();
        return answer;
    }

    private T? Work<T>(TextWork<T> work, CancellationTokenSource time) where T : class
    {
        CodeHighlighter highlighter = _highlighters.TryTake(out CodeHighlighter? kept) ? kept : new CodeHighlighter();
        try
        {
            highlighter.Load(work.Languages);
            time.CancelAfter(work.Limit);
            T? result = work.Do(highlighter, time.Token);
            _highlighters.Add(highlighter);
            return result;
        }
        catch (OperationCanceledException)
        {
            _highlighters.Add(highlighter);
            return null;
        }
        catch (Exception failure)
        {
            logger.LogWarning(failure, "Text workshop: working through a text failed, so it shows without colours or formatting.");
            return null;
        }
        finally
        {
            time.Dispose();
            _places.Release();
        }
    }
}
