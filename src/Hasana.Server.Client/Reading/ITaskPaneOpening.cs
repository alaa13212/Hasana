using Hasana.Application.Tasks;

namespace Hasana.Server.Client.Reading;

/// <summary>Reads everything an opened task shows in one call, ahead of the parts of the pane that ask for it.</summary>
public interface ITaskPaneOpening
{
    /// <summary>Asks for what the task of <paramref name="query" /> shows; what the pane then reads is answered from it.</summary>
    void Begin(TaskPaneQuery query);

    /// <summary>Has every part of the pane that did not read yet ask for itself.</summary>
    void Forget();
}
