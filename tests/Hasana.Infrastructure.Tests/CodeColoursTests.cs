using Hasana.Infrastructure.Highlighting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Infrastructure.Tests;

public sealed class CodeColoursTests : IDisposable
{
    private static readonly TimeSpan NO_TIME = TimeSpan.Zero;
    private static readonly TimeSpan LONG = TimeSpan.FromSeconds(10);
    private static readonly CodeText NUMBER = new("cs", "1");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly FakeTimeProvider _clock = new();
    private readonly StubHighlighter _highlighter = new();
    private readonly CodeColours _colours;
    private Exception? _constructorFailure;

    public CodeColoursTests()
    {
        CodeHighlighters highlighters = new(() => _constructorFailure is { } failure ? throw failure : _highlighter);
        _colours = new CodeColours(new TextWorkshop(NullLogger<TextWorkshop>.Instance), highlighters, _clock, NullLogger<CodeColours>.Instance);
    }

    public void Dispose()
    {
        _highlighter.Release.Set();
        _colours.Dispose();
    }

    [Fact]
    public async Task Colours_that_are_not_ready_soon_hold_up_no_read_and_are_there_for_a_later_one()
    {
        _highlighter.Release.Reset();
        Assert.Equal([null], await FindAsync([NUMBER], TimeSpan.FromMilliseconds(50), Ct));
        Assert.Equal([null], await FindAsync([NUMBER], NO_TIME, Ct));

        _highlighter.Release.Set();

        Assert.NotNull((await FindAsync([NUMBER], LONG, Ct)).Single());
        Assert.NotNull((await FindAsync([NUMBER], NO_TIME, Ct)).Single());
        Assert.Equal(1, _highlighter.Reads);
    }

    [Fact]
    public async Task Code_is_kept_by_its_language_and_content()
    {
        Assert.Equal(["<span class=code-number>1</span>\n", "<span class=code-number>2</span>\n", null],
            await FindAsync([NUMBER, new CodeText("cs", "2"), new CodeText("nonsense", "1")], LONG, Ct));
        Assert.Equal(2, _highlighter.Reads);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_highlighter_that_fails_costs_only_colours_and_is_tried_again_later(bool isConstructor)
    {
        InvalidOperationException failure = new("No grammars");
        if (isConstructor)
            _constructorFailure = failure;
        else
            _highlighter.LoadFailure = failure;

        for (int i = 0; i < 5; i++)
            Assert.Equal([null], await FindAsync([new CodeText("cs", $"{i}")], LONG, Ct));

        Assert.Equal([null], await FindAsync([NUMBER], LONG, Ct));
        _constructorFailure = null;
        _highlighter.LoadFailure = null;
        Assert.Equal([null], await FindAsync([NUMBER], LONG, Ct));

        _clock.Advance(TimeSpan.FromMinutes(1));
        Assert.NotNull((await FindAsync([NUMBER], LONG, Ct)).Single());
    }

    [Fact]
    public async Task A_block_that_fails_leaves_the_others_their_colours()
    {
        IReadOnlyList<string?> found = await FindAsync([new CodeText("cs", StubHighlighter.BROKEN), NUMBER], LONG, Ct);

        Assert.Null(found[0]);
        Assert.NotNull(found[1]);
    }

    [Fact]
    public async Task A_text_stopped_by_its_limit_stays_plain_for_a_while_and_leaves_the_texts_behind_it_for_the_next_read()
    {
        CodeText unreached = new("cs", "2");
        CodeText behind = new("cs", "3");
        StoppedWorkshop workshop = new();
        _highlighter.EndlessBegun = workshop.Stop;
        using CodeColours colours = new(workshop, new CodeHighlighters(() => _highlighter), _clock, NullLogger<CodeColours>.Instance);
        CodeRequest page = new([[new CodeText("cs", StubHighlighter.ENDLESS), unreached], [behind]], null, LONG);

        Assert.Equal([[null, null], [null]], await colours.FindAsync(page, Ct));
        Assert.Equal([[null, null], ["<span class=code-number>3</span>\n"]], await colours.FindAsync(page, Ct));
        Assert.Equal((2, 1), (workshop.Steps, _highlighter.Endless));

        _clock.Advance(TimeSpan.FromMinutes(1));
        CodeRequest grown = page with { Texts = [.. page.Texts, [new CodeText("cs", "4")]] };
        Assert.Equal([[null, null], ["<span class=code-number>3</span>\n"], ["<span class=code-number>4</span>\n"]], await colours.FindAsync(grown, Ct));
        Assert.Equal(2, _highlighter.Endless);
    }

    [Fact]
    public async Task Blocks_that_get_no_place_are_tried_at_the_next_read()
    {
        ClosedWorkshop workshop = new();
        using CodeColours colours = new(workshop, new CodeHighlighters(() => _highlighter), _clock, NullLogger<CodeColours>.Instance);
        CodeRequest page = new([[NUMBER]], 1, LONG);

        Assert.Null((await colours.FindAsync(page, Ct))[0][0]);
        Assert.Null((await colours.FindAsync(page, Ct))[0][0]);

        Assert.Equal(2, workshop.Asked);
    }

    [Fact]
    public async Task Each_text_gets_colours_for_its_first_100_blocks()
    {
        CodeText[] codes = Enumerable.Range(0, 101).Select(i => new CodeText("cs", $"{i}")).ToArray();
        CodeText other = new("cs", "other");

        IReadOnlyList<IReadOnlyList<string?>> found = await _colours.FindAsync(new CodeRequest([codes, [other]], null, LONG), Ct);

        Assert.All(found[0].Take(100), Assert.NotNull);
        Assert.Null(found[0][100]);
        Assert.NotNull(found[1][0]);
    }

    private async Task<IReadOnlyList<string?>> FindAsync(IReadOnlyList<CodeText> codes, TimeSpan wait, CancellationToken cancellationToken) =>
        (await _colours.FindAsync(new CodeRequest([codes], null, wait), cancellationToken))[0];

    /// <summary>Has no place for anyone.</summary>
    private sealed class ClosedWorkshop : ITextWorkshop
    {
        public int Asked { get; private set; }

        public Task<T?> TryRunAsync<T>(TextWork<T> work, CancellationToken cancellationToken) where T : class => throw new NotSupportedException();

        public Task<IHeldTextPlace?> TryTakeAsync(TextAsker asker, TimeSpan limit, CancellationToken cancellationToken)
        {
            Asked++;
            return Task.FromResult<IHeldTextPlace?>(null);
        }
    }

    /// <summary>Has a place for everyone, whose work a test stops.</summary>
    private sealed class StoppedWorkshop : ITextWorkshop, IHeldTextPlace
    {
        private CancellationTokenSource? _stop;

        public int Steps { get; private set; }

        public void Stop() => _stop?.Cancel();

        public Task<T?> TryRunAsync<T>(TextWork<T> work, CancellationToken cancellationToken) where T : class => throw new NotSupportedException();

        public Task<IHeldTextPlace?> TryTakeAsync(TextAsker asker, TimeSpan limit, CancellationToken cancellationToken) => Task.FromResult<IHeldTextPlace?>(this);

        public async Task<T?> TryRunAsync<T>(TimeSpan limit, Func<CancellationToken, T?> work, CancellationToken cancellationToken) where T : class
        {
            Steps++;
            using CancellationTokenSource stop = new();
            _stop = stop;
            try
            {
                return await Task.Run(() => work(stop.Token), CancellationToken.None);
            }
            catch (OperationCanceledException)
            {
                return null;
            }
        }

        public void Dispose()
        {
        }
    }

    private sealed class StubHighlighter : ICodeHighlighter
    {
        public const string BROKEN = "broken";
        public const string ENDLESS = "endless";

        public ManualResetEventSlim Release { get; } = new(true);

        public Exception? LoadFailure { get; set; }

        /// <summary>Runs when a read that never ends by itself has begun.</summary>
        public Action? EndlessBegun { get; set; }

        public int Reads { get; private set; }

        public int Endless { get; private set; }

        public bool Load(string language)
        {
            Release.Wait(CancellationToken.None);
            return LoadFailure is { } failure ? throw failure : language == "cs";
        }

        public IReadOnlyList<IReadOnlyList<CodeSpan>> Read(IReadOnlyList<string> lines, string language, CancellationToken cancellationToken)
        {
            if (lines[0] == BROKEN)
                throw new InvalidOperationException();

            if (lines[0] == ENDLESS)
            {
                Endless++;
                EndlessBegun?.Invoke();
                cancellationToken.WaitHandle.WaitOne();
                cancellationToken.ThrowIfCancellationRequested();
            }

            Reads++;
            return [[new CodeSpan(0, 1, CodeColour.Number)]];
        }
    }
}
