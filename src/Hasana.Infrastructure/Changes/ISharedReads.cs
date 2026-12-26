namespace Hasana.Infrastructure.Changes;

/// <summary>The facts that the steps of one change or one read share, such as who the caller is, a team or a project, each read once for all of them.</summary>
internal interface ISharedReads
{
    /// <summary>Runs <paramref name="steps" />, in which <see cref="OnceAsync{T}" /> keeps what it read. Within the steps of another it shares what those read.</summary>
    Task ShareAsync(Func<Task> steps);

    /// <summary>What <paramref name="read" /> answers; within <see cref="ShareAsync" />, what it answered the first time for the same type and <paramref name="key" />.</summary>
    Task<T> OnceAsync<T>(object key, Func<Task<T>> read);

    /// <summary>Has every fact read again but those of type <typeparamref name="T" />.</summary>
    void ForgetAllBut<T>();
}
