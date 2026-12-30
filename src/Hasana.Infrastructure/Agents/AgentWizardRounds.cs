using System.Text;
using Hasana.Application.Agents;
using Hasana.Application.Attachments;
using Hasana.Application.Refusals;
using Hasana.Application.WizardRounds;
using Hasana.Domain.Attachments;
using Hasana.Domain.Tasks;
using Hasana.Domain.WizardRounds;
using Hasana.Infrastructure.Attachments;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Tasks;
using Hasana.Infrastructure.WizardRounds;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Agents;

internal sealed class AgentWizardRounds(HasanaDbContext db, ITaskAccess tasks, IAttachmentAdding attachments, IWizardRoundService rounds, IWizardAnswering answering, IWizardAsks asks, IWizardProgressReader progress) : IAgentWizardRounds
{
    private const string EXTENSION = ".json";

    public async Task<long> AddAsync(NewAgentWizardRound added, CancellationToken cancellationToken)
    {
        AgentList.RequireWithinLimits(new AgentList(nameof(added.PersonIds), added.PersonIds?.Count) { Max = WizardAskForm.MAX_PEOPLE });
        if (string.IsNullOrWhiteSpace(added.Name))
            throw new RefusedException(Refusal.InvalidAgentFile);

        byte[] content = Encoding.UTF8.GetBytes(added.Content);
        WizardRound round = Read(content);
        long[] personIds = (added.PersonIds ?? []).Distinct().ToArray();
        RequireOpen(await tasks.FindForChangeAsync(added.TaskId, cancellationToken));
        await asks.RequireActiveAsync(personIds, cancellationToken);
        await using MemoryStream stream = new(content);
        NewAttachment file = new(new AttachmentPlace { TaskId = added.TaskId }, NameOf(added.Name), stream, content.Length);
        return await attachments.AddAsync(file, async stored =>
        {
            TaskItem task = stored.Task!;
            RequireOpen(task);
            await asks.NameAsync(new WizardNaming(task, await db.KeepWizardRoundAsync(stored, round, cancellationToken), personIds), cancellationToken);
        }, cancellationToken);
    }

    public async Task<AgentWizardRound> GetAsync(long attachmentId, CancellationToken cancellationToken)
    {
        WizardFileView file = await rounds.GetFileAsync(attachmentId, cancellationToken);
        if (file.Round is null)
            throw new RefusedException(Refusal.NotWizardRound);

        long taskId = await db.Attachments.Where(attachment => attachment.Id == attachmentId).Select(attachment => attachment.TaskId!.Value).SingleAsync(cancellationToken);
        ILookup<long, WizardProgress> people = await progress.ReadAsync(taskId, [attachmentId], cancellationToken);
        Dictionary<long, WizardReplies> finished = (await db.FinishedWizardFiles([attachmentId]).ToListAsync(cancellationToken))
            .ToDictionary(answers => answers.Attachment.AddedById!.Value, answers => new WizardReplies(answers.ReadReplies()));
        return AgentWizardRound.From(new AgentWizardRoundReadout(attachmentId, taskId, file, people[attachmentId].ToList(), finished));
    }

    public async Task AnswerAsync(AgentWizardAnswers answers, CancellationToken cancellationToken)
    {
        AgentList.RequireWithinLimits(new AgentList(nameof(answers.Answers), answers.Answers?.Count));
        if (answers is { Answers: null or [], ShouldFinish: false })
            throw new RefusedException(Refusal.NoWizardAnswers);

        if (answers.Answers is [_, ..] given)
            await answering.AnswerAllAsync(answers.AttachmentId, given.Select(answer => answer.ToForm(answers.AttachmentId)).ToList(), cancellationToken);

        if (answers.ShouldFinish)
            await rounds.FinishAsync(answers.AttachmentId, cancellationToken);
    }

    private static void RequireOpen(TaskItem task)
    {
        if (task.IsClosed)
            throw new RefusedException(Refusal.WizardRoundClosed);
    }

    /// <summary>The round <paramref name="content" /> holds; refuses with <see cref="WizardRoundRefusedException" /> when it holds none.</summary>
    private static WizardRound Read(byte[] content)
    {
        if (content.Length > WizardRound.MAX_BYTES)
            throw new WizardRoundRefusedException([new WizardProblem(WizardProblemKind.TooLarge)]);

        string text = content.ToText() ?? string.Empty;
        return WizardFileReader.Read(text).Round ?? throw new WizardRoundRefusedException(WizardFileReader.FindProblems(text));
    }

    /// <summary>The name a round sent as <paramref name="name" /> is kept under, which ends in <c>.json</c>.</summary>
    private static string NameOf(string name)
    {
        string clean = AttachmentName.Clean(name);
        return AttachmentName.WithEnding(AttachmentMedia.IsJson(clean) ? clean[..^EXTENSION.Length] : clean, EXTENSION);
    }
}
