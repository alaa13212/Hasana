using Hasana.Application.Tasks;

namespace Hasana.Server.Client.Components;

/// <summary>What screens showed lately, with the changes made to it, for the next screen that shows the same.</summary>
public interface IShownBefore
{
    /// <summary>What was kept under <paramref name="key" /> lately; null for nothing.</summary>
    ShownState<T>? Find<T>(object key) where T : class;

    /// <summary>Keeps <paramref name="state" /> under <paramref name="key" />, in place of what was kept there.</summary>
    void Keep<T>(object key, ShownState<T> state) where T : class;

    /// <summary>Makes <paramref name="change" /> to what is kept or is read of it next, until sending it fails.</summary>
    void Change<T>(KeptChange<T> change) where T : class;

    /// <summary>Forgets what is kept of <typeparamref name="T" /> under <paramref name="key" />.</summary>
    void Forget<T>(object key) where T : class;

    /// <summary>Forgets what is kept of <typeparamref name="T" /> and of what shows the same things, all but <paramref name="shown" />.</summary>
    void ForgetLike<T>(object? shown = null) where T : class;

    /// <summary>Makes <paramref name="change" /> to everything kept but <paramref name="shown" />, null for all, until sending it fails, and forgets the task itself.</summary>
    void Follow(SentRowChange change, object? shown);

    /// <summary>Makes <paramref name="change" /> to everything kept at once and runs <paramref name="send" />, taking the change back when that fails.</summary>
    Task MakeRowAsync(RowChange change, Func<Task> send);

    /// <summary>The row of the task with <paramref name="taskId" /> as the screen that read it last shows it; null when none does.</summary>
    TaskRow? FindRow(long taskId);
}
