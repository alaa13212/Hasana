using Hasana.Application.Agents;
using Hasana.Application.Attachments;
using Hasana.Application.Refusals;
using Hasana.Infrastructure.Attachments;
using Hasana.Infrastructure.Changes;

namespace Hasana.Infrastructure.Agents;

/// <summary>Attaches what an agent sends, as the app would for its person.</summary>
internal interface IAgentAttachments
{
    /// <summary>The attachment id that stands for a file not stored yet.</summary>
    const long NOT_STORED_ID = 0;

    /// <summary>The files decoded and checked against the size limit, nothing stored yet; refuses with <see cref="Refusal.InvalidAgentFile" /> or <see cref="Refusal.AttachmentTooLarge" />.</summary>
    Task<IReadOnlyList<FileIntake>> DecodeAsync(IReadOnlyList<AgentFile> files, CancellationToken cancellationToken);

    /// <summary>Refuses unless each of <paramref name="links" /> can be attached and, for a <paramref name="place" /> that is there already, the caller may add to it.</summary>
    Task RequireAsync(AttachmentPlace? place, IReadOnlyList<AgentLink> links, CancellationToken cancellationToken);

    /// <summary>
    ///     Stores <paramref name="files" />, then runs <paramref name="steps" /> on them as <see cref="IWorkChanges.ChangeTogetherAsync(Func{Task}, CancellationToken)" /> does; a change made again runs on the same stored files, and one
    ///     that fails leaves none.
    /// </summary>
    Task ChangeWithFilesAsync(IReadOnlyList<FileIntake> files, Func<IReadOnlyList<StoredFile>, Task> steps, CancellationToken cancellationToken);

    /// <summary>The ids of <paramref name="files" /> once attached at <paramref name="place" />.</summary>
    Task<IReadOnlyList<long>> AttachAsync(AttachmentPlace place, IReadOnlyList<StoredFile> files, CancellationToken cancellationToken);

    /// <summary>Attaches <paramref name="links" /> at <paramref name="place" />.</summary>
    Task LinkAsync(AttachmentPlace place, IReadOnlyList<AgentLink> links, CancellationToken cancellationToken);

    /// <summary>The links as forms for <paramref name="place" />, unchecked: the service that takes a form checks it.</summary>
    IReadOnlyList<NewLinkForm> LinkFormsOf(AttachmentPlace place, IReadOnlyList<AgentLink> links);
}
