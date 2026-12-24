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

    /// <summary>How many code blocks of one text get colours.</summary>
    private const int MAX_BLOCKS = 100;

    /// <summary>How long the texts of one request may wait for a place in the workshop.</summary>
    private static readonly TimeSpan PLACE_LIMIT = TimeSpan.FromSeconds(15);

    /// <summary>How long colouring all the missing texts of one request may take together.</summary>
    private static readonly TimeSpan TEXTS_LIMIT = TimeSpan.FromSeconds(15);

    /// <summary>How long a block that could not be coloured stays plain before it is tried again.</summary>
    private static readonly TimeSpan RETRY_AFTER = TimeSpan.FromMinutes(1);

    private readonly ConcurrentDictionary<CodeText, TaskCompletionSource<string?>> _awaited = new();
    private readonly MemoryCache _kept = new(new MemoryCacheOptions { SizeLimit = MAX_KEPT_LENGTH });

    public void Dispose() => _kept.Dispose();

    public async Task<IReadOnlyList<IReadOnlyList<string?>>> FindAsync(CodeRequest request, CancellationToken cancellationToken)
    {
        List<MissingText> missing = new();
        List<Task<string?>[]> found = request.Texts.Select(codes => FindText(codes, missing)).ToList();
        if (missing.Count > 0)
            _ = ReadAsync(missing, request.PersonId);

        await WaitAsync(Task.WhenAll(found.SelectMany(htmls => htmls)), request.Wait, cancellationToken);
        return found.Select(htmls => htmls.Select(html => html.IsCompleted ? html.Result : null).ToList()).ToList();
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

    /// <summary>The HTML of each of the <paramref name="codes" /> of one text; adds the text to <paramref name="missing" /> with those that are neither kept nor on their way.</summary>
    private Task<string?>[] FindText(IReadOnlyList<CodeText> codes, List<MissingText> missing)
    {
        MissingText text = new(new List<CodeText>());
        Task<string?>[] found = codes.Select((code, i) => i < MAX_BLOCKS ? Find(code, text) : Task.FromResult<string?>(null)).ToArray();
        if (text.Codes.Count > 0)
            missing.Add(text);

        return found;
    }

    /// <summary>The HTML of <paramref name="code" />, kept or on its way; adds it to <paramref name="text" /> when it is neither.</summary>
    private Task<string?> Find(CodeText code, MissingText text)
    {
        if (_kept.TryGetValue(code, out Coloured? kept) && kept is not null && !(kept.RetryAt <= clock.GetUtcNow()))
            return Task.FromResult(kept.Html);

        TaskCompletionSource<string?> started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource<string?> awaited = _awaited.GetOrAdd(code, started);
        if (awaited == started)
        {
            text.Codes.Add(code);
            text.HasFailed |= kept is not null;
        }

        return awaited.Task;
    }

    private async Task ReadAsync(List<MissingText> texts, long? personId)
    {
        using (IHeldTextPlace? held = await workshop.TryTakeAsync(new TextAsker(TextPlace.RichText, personId), PLACE_LIMIT, CancellationToken.None))
        {
            if (held is not null)
                await held.TryRunAsync(TEXTS_LIMIT, stop => ReadAll(texts, stop), CancellationToken.None);
        }

        foreach (MissingText text in texts)
            GiveUp(text);
    }

    /// <summary>Colours <paramref name="texts" />, those that failed before after the others.</summary>
    private object? ReadAll(List<MissingText> texts, CancellationToken cancellationToken)
    {
        foreach (MissingText text in texts.OrderBy(text => text.HasFailed))
        {
            cancellationToken.ThrowIfCancellationRequested();
            text.IsBegun = true;
            foreach (CodeText code in text.Codes)
                Read(code, cancellationToken);
        }

        return null;
    }

    /// <summary>Leaves the blocks of <paramref name="text" /> that have no answer yet plain, for a while when their text was begun.</summary>
    private void GiveUp(MissingText text)
    {
        foreach (CodeText code in text.Codes.Where(_awaited.ContainsKey))
        {
            if (text.IsBegun)
                KeepPlain(code);

            Answer(code, null);
        }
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
            KeepPlain(code);
        }

        Answer(code, html);
    }

    /// <summary>Keeps <paramref name="code" /> without colours until it is tried again.</summary>
    private void KeepPlain(CodeText code) => Keep(code, new Coloured(null, clock.GetUtcNow() + RETRY_AFTER));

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

    /// <summary>The blocks of one text whose colours are to be read.</summary>
    private sealed record MissingText(List<CodeText> Codes)
    {
        private volatile bool _isBegun;

        /// <summary>Whether one of the blocks was left plain by an earlier try.</summary>
        public bool HasFailed { get; set; }

        public bool IsBegun
        {
            get => _isBegun;
            set => _isBegun = value;
        }
    }
}
