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
        Assert.Equal([null], await _colours.FindAsync([NUMBER], TimeSpan.FromMilliseconds(50), Ct));
        Assert.Equal([null], await _colours.FindAsync([NUMBER], NO_TIME, Ct));

        _highlighter.Release.Set();

        Assert.NotNull((await _colours.FindAsync([NUMBER], LONG, Ct)).Single());
        Assert.NotNull((await _colours.FindAsync([NUMBER], NO_TIME, Ct)).Single());
        Assert.Equal(1, _highlighter.Reads);
    }

    [Fact]
    public async Task Code_is_kept_by_its_language_and_content()
    {
        Assert.Equal(["<span class=code-number>1</span>\n", "<span class=code-number>2</span>\n", null],
            await _colours.FindAsync([NUMBER, new CodeText("cs", "2"), new CodeText("nonsense", "1")], LONG, Ct));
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
            Assert.Equal([null], await _colours.FindAsync([new CodeText("cs", $"{i}")], LONG, Ct));

        Assert.Equal([null], await _colours.FindAsync([NUMBER], LONG, Ct));
        _constructorFailure = null;
        _highlighter.LoadFailure = null;
        Assert.Equal([null], await _colours.FindAsync([NUMBER], LONG, Ct));

        _clock.Advance(TimeSpan.FromMinutes(1));
        Assert.NotNull((await _colours.FindAsync([NUMBER], LONG, Ct)).Single());
    }

    [Fact]
    public async Task A_block_that_fails_leaves_the_others_their_colours()
    {
        IReadOnlyList<string?> found = await _colours.FindAsync([new CodeText("cs", StubHighlighter.BROKEN), NUMBER], LONG, Ct);

        Assert.Null(found[0]);
        Assert.NotNull(found[1]);
    }

    private sealed class StubHighlighter : ICodeHighlighter
    {
        public const string BROKEN = "broken";

        public ManualResetEventSlim Release { get; } = new(true);

        public Exception? LoadFailure { get; set; }

        public int Reads { get; private set; }

        public bool Load(string language)
        {
            Release.Wait(CancellationToken.None);
            return LoadFailure is { } failure ? throw failure : language == "cs";
        }

        public IReadOnlyList<IReadOnlyList<CodeSpan>> Read(IReadOnlyList<string> lines, string language, CancellationToken cancellationToken)
        {
            if (lines[0] == BROKEN)
                throw new InvalidOperationException();

            Reads++;
            return [[new CodeSpan(0, 1, CodeColour.Number)]];
        }
    }
}
