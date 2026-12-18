using Hasana.Application.Agents;
using Hasana.Application.Attachments;
using Hasana.Application.Refusals;

namespace Hasana.Infrastructure.Agents;

/// <summary>Attaches what an agent sends, as the app would for its person.</summary>
internal interface IAgentAttachments
{
    /// <summary>The files decoded and checked against the size limit, nothing stored yet; refuses with <see cref="Refusal.InvalidAgentFile" /> or <see cref="Refusal.AttachmentTooLarge" />.</summary>
    Task<IReadOnlyList<DecodedFile>> DecodeAsync(IReadOnlyList<AgentFile> files, CancellationToken cancellationToken);

    /// <summary>The ids of <paramref name="files" /> stored and attached at <paramref name="place" />.</summary>
    Task<IReadOnlyList<long>> StoreAsync(AttachmentPlace place, IReadOnlyList<DecodedFile> files, CancellationToken cancellationToken);

    /// <summary>Attaches <paramref name="links" /> at <paramref name="place" />.</summary>
    Task LinkAsync(AttachmentPlace place, IReadOnlyList<AgentLink> links, CancellationToken cancellationToken);

    /// <summary>The links as forms for <paramref name="place" />, unchecked: the service that takes a form checks it.</summary>
    IReadOnlyList<NewLinkForm> LinkFormsOf(AttachmentPlace place, IReadOnlyList<AgentLink> links);
}
