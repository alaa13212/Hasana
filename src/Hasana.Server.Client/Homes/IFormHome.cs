using Hasana.Application.Forms;

namespace Hasana.Server.Client.Homes;

/// <summary>What a Form that is changed belongs to: a project, or a project template, where nobody can fill it in.</summary>
public interface IFormHome
{
    /// <summary>The Form with <paramref name="formId" /> to be changed.</summary>
    Task<EditedForm> ReadAsync(long formId, CancellationToken cancellationToken);

    /// <summary>Replaces what the Form holds with <paramref name="content" />, a change of its save numbered <paramref name="version" />, and answers the number of this save.</summary>
    Task<int> SaveAsync(FormContentForm content, int version);

    /// <summary>Has the team that owns the project offer the Form with <paramref name="formId" /> while it is open, or offer it no more.</summary>
    Task SetOfferedAsync(long formId, bool isOffered);
}
