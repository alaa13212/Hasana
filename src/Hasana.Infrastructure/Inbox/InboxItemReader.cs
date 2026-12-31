using Hasana.Application.AccessRequests;
using Hasana.Application.Inbox;
using Hasana.Application.Localisation;
using Hasana.Application.Tasks;
using Hasana.Application.Visibility;
using Hasana.Domain.AccessRequests;
using Hasana.Domain.Extensions;
using Hasana.Domain.Inbox;
using Hasana.Domain.Localisation;
using Hasana.Domain.Names;
using Hasana.Domain.People;
using Hasana.Domain.Reviews;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Appreciations;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Inbox;

internal sealed class InboxItemReader(HasanaDbContext db, IVisibility visibility, IPageLanguage pageLanguage, INoticeWriter writer, IInboxStandingReader standings, IInboxNoteReader notes, IAppreciationNotices appreciations, ITaskRowFacetReader rowFacets) : IInboxItemReader
{
    public IQueryable<InboxItem> ReadableBy(ReadScope scope) => ReadableWithBehindBy(scope).Where(item => item.InFrontId == null);

    public IQueryable<InboxItem> ReadableWithBehindBy(ReadScope scope) =>
        db.InboxItems.Where(item => item.RecipientId == scope.PersonId
                                    && (item.Comment == null || item.Comment.DeletedAt == null)
                                    && (item.StatusUpdateComment == null || item.StatusUpdateComment.DeletedAt == null)
                                    && (item.Kind != NoticeKind.FormFullToday || item.Form != null)
                                    && (item.TaskId == null || db.Tasks.Where(scope.Tasks).Any(task => task.Id == item.TaskId))
                                    && (item.ProjectId == null || db.Projects.Where(scope.Projects).Any(project => project.Id == item.ProjectId))
                                    && (item.PortfolioId == null || db.Portfolios.Where(scope.Portfolios).Any(portfolio => portfolio.Id == item.PortfolioId))
                                    && (item.GoalId == null || db.Goals.Where(scope.Goals).Any(goal => goal.Id == item.GoalId))
                                    && (item.ProjectTemplateId == null || db.ProjectTemplates.Where(scope.ProjectTemplates).Any(template => template.Id == item.ProjectTemplateId))
                                    && (item.TaskTemplateId == null || db.TaskTemplates.Any(template => template.Id == item.TaskTemplateId))
                                    && (item.AccessRequestId == null || db.AccessRequests.Any(request => request.Id == item.AccessRequestId)));

    public async Task<IReadOnlyList<InboxItemView>> ReadAsync(InboxReading reading, IQueryable<InboxItem> items, CancellationToken cancellationToken)
    {
        (ReadScope scope, PrivateNames hidden) = reading;
        List<InboxItem> read = await items.Include(item => item.Actor).Include(item => item.Rule!.Project).Include(item => item.Rule!.Team).Include(item => item.Task).Include(item => item.GivenTo).Include(item => item.Team).Include(item => item.AsanaProject).Include(item => item.Project).Include(item => item.Form).Include(item => item.Portfolio).Include(item => item.Goal).Include(item => item.ProjectTemplate).Include(item => item.TaskTemplate)
            .Include(item => item.AccessRequest!.Project!.Team).Include(item => item.AccessRequest!.Portfolio!.Team).Include(item => item.AccessRequest!.Goal!.Team).Include(item => item.AccessRequest!.AnsweredBy)
            .Include(item => item.AgentConnection!.AgentClient).Include(item => item.DecisionRounds).Include(item => item.Verdict).Include(item => item.Comment).Include(item => item.StatusUpdateComment).AsNoTracking().ToListAsync(cancellationToken);
        long[] taskIds = read.Select(item => item.TaskId).OfType<long>().Distinct().ToArray();
        Dictionary<long, TaskPage> pages = (await db.ReadPagesOfReadableTasksAsync(scope, taskIds, cancellationToken)).ToDictionary(task => task.Id);
        IReadOnlyDictionary<long, IReadOnlyList<TagSummary>> tags = await rowFacets.ReadTagsAsync(scope, taskIds, cancellationToken);
        Language language = pageLanguage.Current ?? await db.People.Where(person => person.Id == scope.PersonId).Select(person => person.Language).SingleAsync(cancellationToken);
        IReadOnlySet<AccessItem> readable = await visibility.ReadableAmongAsync(scope, read.Select(item => item.AccessRequest?.Item).OfType<AccessItem>().ToList(), cancellationToken);
        IReadOnlyDictionary<long, AskedStanding> asked = await standings.ReadAsync(read, cancellationToken);
        IReadOnlyDictionary<long, string> written = hidden.IsEveryNameShown ? await notes.ReadAsync(read, cancellationToken) : new Dictionary<long, string>();
        KnownNames known = await db.ReadKnownNamesAsync(reading, read, cancellationToken);
        Dictionary<long, InboxGroupView> groups = GroupsOf(read, new GroupReader(known, language));
        IReadOnlyDictionary<long, NamesAndOthers> givers = await appreciations.ReadGiversAsync(read, cancellationToken);
        IReadOnlySet<long> answerable = await FindAnswerableAsync(read, scope.PersonId, cancellationToken);
        return read.Select(item => ViewOf(new Placed(item, item.TaskId is { } taskId ? pages.GetValueOrDefault(taskId) : null, readable, asked[item.Id])
        {
            IsRuleKnown = item.RuleId is { } ruleId && known.RuleIds.Contains(ruleId),
            IsPrivate = hidden.ItemIds.Contains(item.Id),
            Group = groups.GetValueOrDefault(item.Id),
            Note = written.GetValueOrDefault(item.Id),
            Givers = givers.GetValueOrDefault(item.Id),
            Tags = item.TaskId is { } taggedId ? tags.GetValueOrDefault(taggedId, []) : [],
            IsAccessAnswerable = item.AccessRequestId is { } requestId && answerable.Contains(requestId),
        }, language)).ToList();
    }

    /// <summary>The ids of the open Access requests <paramref name="read" /> tells of that the person with <paramref name="personId" /> may answer.</summary>
    private async Task<IReadOnlySet<long>> FindAnswerableAsync(IReadOnlyList<InboxItem> read, long personId, CancellationToken cancellationToken)
    {
        List<AccessRequest> open = read.Select(item => item.AccessRequest).OfType<AccessRequest>().Where(request => request.IsOpen).ToList();
        IReadOnlySet<long?> routed = await db.FindRoutedToAsync(open.Select(request => request.ItemTeam?.Id).Distinct().ToArray(), personId, cancellationToken);
        return open.Where(request => routed.Contains(request.ItemTeam?.Id)).Select(request => request.Id).ToHashSet();
    }

    /// <summary>The Inbox groups that two or more of <paramref name="read" /> form, by the id of each of their items, as <paramref name="reader" /> reads them.</summary>
    private Dictionary<long, InboxGroupView> GroupsOf(IReadOnlyList<InboxItem> read, GroupReader reader)
    {
        Dictionary<long, InboxGroupView> groups = [];
        foreach (IGrouping<(string?, int), InboxItem> group in read.Where(item => item.GroupKey is not null).GroupBy(item => (item.GroupKey, item.GroupNumber)))
        {
            long[] ids = group.Select(item => item.Id).ToArray();
            if (ids.Length < 2)
                continue;

            GroupWording wording = GroupWording.Of(group.ToList(), reader.Known);
            InboxGroupView view = InboxGroupView.Of(ids, new InboxGroupWords(writer.WriteGroup(wording, reader.Language), wording.Subject));
            foreach (long id in ids)
                groups.Add(id, view);
        }

        return groups;
    }

    private InboxItemView ViewOf(Placed placed, Language language)
    {
        InboxItem item = placed.Item;
        AccessRequest? request = item.AccessRequest;
        NoticeWording wording = request is null
            ? new NoticeWording(item.Kind, item.ActorKind, placed.IsRuleKnown && item.ActorKind == ActorKind.Rule ? item.Rule!.Name : item.ActorKind.NameOf(item.Actor), item.Task?.Name, item.Team?.Name, item.MentionPlace,
                item.AgentConnection?.AgentClient.Name, item.FileName, item.RefusedItems, item.MappingRows, item.AsanaProject?.Name ?? item.Form?.Name ?? item.TaskTemplate?.Name ?? item.ProjectTemplate?.Name ?? item.Project?.Name ?? item.Portfolio?.Name ?? item.Goal?.Name ?? item.GoalName ?? item.DailyCheckChannel,
                GoalResult: item.GoalResult, Rule: placed.IsRuleKnown ? item.Rule!.Name : null, IsPrivate: placed.IsPrivate, IsOfMyRule: item.Rule is { Holder.IsPerson: true }, Givers: placed.Givers)
            {
                IsVerdictChange = item is { Verdict.IsChange: true, MentionPlace: null, Kind: not NoticeKind.WorkRejected },
                GivenTo = item.GivenTo?.Name,
                Expected = item.Kind == NoticeKind.ExpectedDeliverableNotNeeded ? new ExpectedDeliverableName(item.ExpectedName, item.ExpectedCarries) : null,
                MissingExpected = item.MissingExpected ?? [],
                IsGivenToActor = item.GivenToId is { } givenToId && givenToId == item.ActorId,
            }
            : AccessWordingOf(item, !placed.IsPrivate && placed.ReadableAskedFor.Contains(request.Item));
        return InboxItemView.From(item, new InboxItemReadout(writer.Write(wording, language), placed.Page?.PageProjectId, request is null ? null : AccessRequestView.From(request), placed.Standing.Heading is { } heading ? writer.WriteHeading(heading, language) : placed.Standing.Asked, placed.Standing.Standing,
            wording.Task ?? wording.Project)
        {
            IsRuleKnown = placed.IsRuleKnown,
            PageProjectName = placed.Page?.PageProjectName,
            Group = placed.Group,
            Note = placed.Note ?? placed.Standing.Note,
            Tags = placed.Tags,
            IsAccessAnswerable = placed.IsAccessAnswerable,
        });
    }

    /// <summary>The wording of an item about an Access request, naming the item asked for only when <paramref name="isReadable" />.</summary>
    private static NoticeWording AccessWordingOf(InboxItem item, bool isReadable)
    {
        AccessRequest request = item.AccessRequest!;
        return new NoticeWording(item.Kind, item.ActorKind, item.ActorKind.NameOf(item.Actor), Task: null, request.ItemTeam?.Name, MentionedIn: null, Project: isReadable ? request.ItemName : null,
            AccessKind: request.Item.Kind);
    }

    /// <summary>Who reads Inbox groups: what they may know by name, and their language.</summary>
    private readonly record struct GroupReader(KnownNames Known, Language Language);

    private sealed record Placed(InboxItem Item, TaskPage? Page, IReadOnlySet<AccessItem> ReadableAskedFor, AskedStanding Standing)
    {
        /// <summary>Whether the reader may know by name the Rule whose change the item tells of.</summary>
        public bool IsRuleKnown { get; init; }

        /// <summary>Whether the item is worded without the name of what it is about.</summary>
        public bool IsPrivate { get; init; }

        /// <summary>The Inbox group the item shows in; null when it has a row of its own.</summary>
        public InboxGroupView? Group { get; init; }

        /// <summary>The start of what a person wrote with the change the item tells of; null for nothing.</summary>
        public string? Note { get; init; }

        /// <summary>Who gave the Appreciations the item tells of; null for one of any other kind.</summary>
        public NamesAndOthers? Givers { get; init; }

        /// <summary>The Tags the reader sees on the task the item is about.</summary>
        public IReadOnlyList<TagSummary> Tags { get; init; } = [];

        /// <summary>Whether the item is about an open Access request the reader may answer.</summary>
        public bool IsAccessAnswerable { get; init; }
    }
}
