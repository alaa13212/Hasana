using Hasana.Application.Agents;
using Hasana.Application.Attachments;
using Hasana.Application.Refusals;
using Hasana.Application.Validation;

namespace Hasana.Infrastructure.Agents;

internal sealed class AgentAttachments(IAttachmentService attachments, IAttachmentContentService content) : IAgentAttachments
{
    private const int BASE64_CHARACTERS_PER_GROUP = 4;
    private const int BYTES_PER_GROUP = 3;

    public async Task<IReadOnlyList<DecodedFile>> DecodeAsync(IReadOnlyList<AgentFile> files, CancellationToken cancellationToken)
    {
        if (files.Count == 0)
            return [];

        long limit = await attachments.GetSizeLimitAsync(cancellationToken);
        if (files.Any(file => string.IsNullOrWhiteSpace(file.Name)))
            throw new RefusedException(Refusal.InvalidAgentFile);

        if (files.Any(file => file.ContentBase64.Length / BASE64_CHARACTERS_PER_GROUP * BYTES_PER_GROUP > limit + BYTES_PER_GROUP))
            throw new RefusedException(Refusal.AttachmentTooLarge);

        return files.Select(Decode).ToList();
    }

    public async Task<IReadOnlyList<long>> StoreAsync(AttachmentPlace place, IReadOnlyList<DecodedFile> files, CancellationToken cancellationToken)
    {
        List<long> ids = new();
        foreach (DecodedFile file in files)
        {
            await using MemoryStream stream = new(file.Content);
            ids.Add(await content.AddAsync(new NewAttachment(place, file.Name, stream, file.Content.Length), cancellationToken));
        }

        return ids;
    }

    public async Task LinkAsync(AttachmentPlace place, IReadOnlyList<AgentLink> links, CancellationToken cancellationToken)
    {
        foreach (NewLinkForm form in ValidatedFormsOf(place, links))
            await attachments.AddLinkAsync(form, cancellationToken);
    }

    public IReadOnlyList<NewLinkForm> ValidatedFormsOf(AttachmentPlace place, IReadOnlyList<AgentLink> links)
    {
        List<NewLinkForm> forms = links.Select(link => new NewLinkForm { Place = place, Url = link.Url, Name = link.Name ?? string.Empty }).ToList();
        forms.ForEach(RefusalRules.Enforce);
        return forms;
    }

    private static DecodedFile Decode(AgentFile file)
    {
        try
        {
            return new DecodedFile(file.Name, Convert.FromBase64String(file.ContentBase64));
        }
        catch (FormatException)
        {
            throw new RefusedException(Refusal.InvalidAgentFile);
        }
    }
}
