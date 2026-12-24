using System.Collections.Concurrent;
using Hasana.Infrastructure.Extensions;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.Highlighting;

internal sealed class CodeColours(ITextWorkshop workshop, ICodeHighlighters highlighters, TimeProvider clock, ILogger<CodeColours> logger) : ICodeColours, IDisposable
{
    /// <summary>How many characters of code and its HTML are kept.</summary>
    private const int MAX_KEPT_LENGTH = 32 * 1024 * 1024;

    /// <summary>What a kept block takes besides its characters, in characters.</summary>
    private const int ENTRY_LENGTH = 128;

    /// <summary>How long colouring the blocks of one text may take, however many readers wait for them.</summary>
    private static readonly TimeSpan TEXT_LIMIT = TimeSpan.FromSeconds(15);

    /// <summary>How long a block that could not be coloured stays plain before it is tried again.</summary>
    private static readonly TimeSpan RETRY_AFTER = TimeSpan.FromMinutes(1);

    private readonly ConcurrentDictionary<CodeText, TaskCompletionSource<string?>> _awaited = new();
    private readonly MemoryCache _kept = new(new MemoryCacheOptions { SizeLimit = MAX_KEPT_LENGTH });

    public void Dispose() => _kept.Dispose();

    public async Task<IReadOnlyList<string?>> FindAsync(IReadOnlyList<CodeText> codes, TimeSpan wait, CancellationToken cancellationToken)
    {
        List<CodeText> missing = new();
        Task<string?>[] found = codes.Select(code => Find(code, missing)).ToArray();
        if (missing.Count > 0)
            _ = ReadAsync(missing);

        await WaitAsync(Task.WhenAll(found), wait, cancellationToken);
        return found.Select(html => html.IsCompleted ? html.Result : null).ToList();
    }

    /// <summary>Ends with <paramref name="work" />, or after <paramref name="limit" /> without it.</summary>
    private static async Task WaitAsync(Task work, TimeSpan limit, CancellationToken cancellationToken)
    {
        if (limit <= TimeSpan.Zero || work.IsCompleted)
            return;

        using CancellationTokenSource time = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        time.CancelAfter(limit);
        try
        {
            await work.WaitAsync(time.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
        }
    }

    /// <summary>The HTML of <paramref name="code" />, kept or on its way; adds it to <paramref name="missing" /> when it is neither.</summary>
    private Task<string?> Find(CodeText code, List<CodeText> missing)
    {
        if (_kept.TryGetValue(code, out Coloured? kept) && kept is not null && !(kept.RetryAt <= clock.GetUtcNow()))
            return Task.FromResult(kept.Html);

        TaskCompletionSource<string?> started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource<string?> awaited = _awaited.GetOrAdd(code, started);
        if (awaited == started)
            missing.Add(code);

        return awaited.Task;
    }

    private async Task ReadAsync(List<CodeText> codes)
    {
        await workshop.TryRunAsync(new TextWork<object>(TextPlace.RichText, TEXT_LIMIT, stop =>
        {
            foreach (CodeText code in codes)
                Read(code, stop);

            return null;
        }), CancellationToken.None);
        foreach (CodeText code in codes)
            Answer(code, null);
    }

    private void Read(CodeText code, CancellationToken cancellationToken)
    {
        string? html = null;
        try
        {
            html = highlighters.ReadBlock(code, cancellationToken);
            Keep(code, new Coloured(html));
        }
        catch (Exception failure) when (failure is not OperationCanceledException)
        {
            logger.LogWarning(failure, "Code colours: a code block shows without colours. Language={Language} Length={Length}.", code.Language, code.Content.Length);
            Keep(code, new Coloured(null, clock.GetUtcNow() + RETRY_AFTER));
        }

        Answer(code, html);
    }

    private void Keep(CodeText code, Coloured coloured) => _kept.Set(code, coloured, new MemoryCacheEntryOptions
    {
        Size = ENTRY_LENGTH + code.Language.Length + code.Content.Length + (coloured.Html?.Length ?? 0),
    });

    /// <summary>Gives <paramref name="html" /> to whoever waits for <paramref name="code" />.</summary>
    private void Answer(CodeText code, string? html)
    {
        if (_awaited.TryRemove(code, out TaskCompletionSource<string?>? awaited))
            awaited.TrySetResult(html);
    }

    /// <summary>The HTML of a block, null when it stays plain; one that failed is tried again at <paramref name="RetryAt" />.</summary>
    private sealed record Coloured(string? Html, DateTimeOffset? RetryAt = null);
}
