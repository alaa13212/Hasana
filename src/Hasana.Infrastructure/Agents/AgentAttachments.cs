using Hasana.Application.Agents;
using Hasana.Application.Attachments;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Validation;
using Hasana.Infrastructure.Attachments;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.Agents;

internal sealed class AgentAttachments(IAttachmentService attachments, IAttachmentAdding adding, IUploadIntake intake, IWorkChanges changes, ICurrentSession session) : IAgentAttachments
{
    private const int BASE64_CHARACTERS_PER_GROUP = 4;
    private const int BYTES_PER_GROUP = 3;

    public async Task<IReadOnlyList<FileIntake>> DecodeAsync(IReadOnlyList<AgentFile> files, CancellationToken cancellationToken)
    {
        if (files.Count == 0)
            return [];

        long limit = await attachments.GetSizeLimitAsync(cancellationToken);
        if (files.Any(file => string.IsNullOrWhiteSpace(file.Name)))
            throw new RefusedException(Refusal.InvalidAgentFile);

        if (files.Any(file => file.ContentBase64.Length / BASE64_CHARACTERS_PER_GROUP * BYTES_PER_GROUP > limit + BYTES_PER_GROUP))
            throw new RefusedException(Refusal.AttachmentTooLarge);

        return files.Select(file => Decode(file, limit)).ToList();
    }

    public async Task RequireAsync(AttachmentPlace? place, IReadOnlyList<AgentLink> links, CancellationToken cancellationToken)
    {
        foreach (NewLinkForm form in LinkFormsOf(place ?? new AttachmentPlace(), links))
            RefusalRules.Enforce(form);

        if (place is not null)
            await adding.RequireAsync(place, cancellationToken);
    }

    public async Task ChangeWithFilesAsync(IReadOnlyList<FileIntake> files, Func<IReadOnlyList<StoredFile>, Task> steps, CancellationToken cancellationToken)
    {
        await intake.StoreAsync(new UploadBatch(files, session.RequirePersonId()) { IsSentAtOnce = true }, async stored =>
        {
            await changes.ChangeTogetherAsync(() => steps(stored), cancellationToken);
            return stored.Count;
        }, cancellationToken);
    }

    public async Task<IReadOnlyList<long>> AttachAsync(AttachmentPlace place, IReadOnlyList<StoredFile> files, CancellationToken cancellationToken)
    {
        List<long> ids = new();
        foreach (StoredFile file in files)
            ids.Add(await adding.AttachAsync(place, file, cancellationToken));

        return ids;
    }

    public async Task LinkAsync(AttachmentPlace place, IReadOnlyList<AgentLink> links, CancellationToken cancellationToken)
    {
        foreach (NewLinkForm form in LinkFormsOf(place, links))
            await attachments.AddLinkAsync(form, cancellationToken);
    }

    public IReadOnlyList<NewLinkForm> LinkFormsOf(AttachmentPlace place, IReadOnlyList<AgentLink> links) =>
        links.Select(link => new NewLinkForm { Place = place, Url = link.Url, Name = link.Name ?? string.Empty }).ToList();

    private static FileIntake Decode(AgentFile file, long limit)
    {
        try
        {
            byte[] content = Convert.FromBase64String(file.ContentBase64);
            return new FileIntake(file.Name, new MemoryStream(content), content.Length, limit);
        }
        catch (FormatException)
        {
            throw new RefusedException(Refusal.InvalidAgentFile);
        }
    }
}
