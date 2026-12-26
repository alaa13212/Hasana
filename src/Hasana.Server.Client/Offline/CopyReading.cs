using Hasana.Application.Refusals;
using Hasana.RemoteService;

namespace Hasana.Server.Client.Offline;

/// <summary>Collects what a screen's read was answered with: how old its copies are and which answers are still to come.</summary>
public sealed class CopyReading
{
    private static readonly AsyncLocal<CopyReading?> CURRENT = new();

    /// <summary>The reading under way; null when nobody collects.</summary>
    internal static CopyReading? Current => CURRENT.Value is { _isOver: false } reading ? reading : null;

    private readonly Dictionary<string, Task> _answers;
    private readonly List<Task> _late = [];
    private bool _isOver;

    /// <summary>When the oldest copy read was made; null when Hasana answered everything.</summary>
    public DateTimeOffset? CopiedAt { get; private set; }

    /// <summary>Whether a copy stands in at once for what Hasana has not answered, as the person waited for it before.</summary>
    public bool IsOverdue { get; set; }

    /// <summary>Whether a copy stood in for an answer that may still come.</summary>
    public bool IsAnswerLate => _late.Count > 0;

    /// <summary>Whether a late answer came as a failure, which says nothing about what was read.</summary>
    public bool HasLateFailure => _late.Exists(answer => answer.Exception is { InnerException: not RefusedException });

    private CopyReading(IEnumerable<KeyValuePair<string, Task>> answers) => _answers = new Dictionary<string, Task>(answers);

    /// <summary>Collects for the reads that the calling method makes from here on, which take what <paramref name="earlier" /> asked for instead of asking again.</summary>
    public static CopyReading Start(CopyReading? earlier = null) => CURRENT.Value = new CopyReading(earlier?._answers ?? []);

    /// <summary>Notes that the read under way was answered with a copy made at <paramref name="at" />.</summary>
    public static void Note(DateTimeOffset at)
    {
        if (Current is { } reading && (reading.CopiedAt is not { } oldest || at < oldest))
            reading.CopiedAt = at;
    }

    /// <summary>Collects nothing more.</summary>
    public void End() => _isOver = true;

    /// <summary>Forgets every answer, which something changed since.</summary>
    public void Forget() => _answers.Clear();

    /// <summary>Forgets the answers still to come.</summary>
    public void ForgetLate()
    {
        foreach (string key in _answers.Where(answer => !answer.Value.IsCompleted).Select(answer => answer.Key).ToList())
            _answers.Remove(key);
    }

    /// <summary>Waits until one of the late answers comes or fails.</summary>
    public Task WhenAnsweredAsync() => Task.WhenAny(_late);

    /// <summary>The answer to <paramref name="read" /> asked for before, which may still be to come; null for none, or when there was no connection for it.</summary>
    internal Task<RemoteAnswer<TResult>>? Find<TResult>(StoredRead read) =>
        _answers.GetValueOrDefault(read.Key) is Task<RemoteAnswer<TResult>> { IsCanceled: false } answer && answer.Exception?.InnerException is not RefusedException { Reason: Refusal.NoConnection } ? answer : null;

    /// <summary>Keeps <paramref name="answer" /> as the one to <paramref name="read" />.</summary>
    internal void Keep(StoredRead read, Task answer) => _answers[read.Key] = answer;

    /// <summary>The late answer of this type that came; null when it failed or is still to come.</summary>
    internal Task<RemoteAnswer<TResult>>? FindLate<TResult>() => _late.OfType<Task<RemoteAnswer<TResult>>>().FirstOrDefault(answer => answer.IsCompletedSuccessfully);

    /// <summary>Notes that a copy stood in for <paramref name="answer" />.</summary>
    internal void NoteLate(Task answer) => _late.Add(answer);
}
