using Hasana.Application.Reviews;

namespace Hasana.Infrastructure.Reviews;

/// <summary>What one request asks about a task: a request for approval, null for none, and new rounds of deliverables sent back.</summary>
internal sealed record ApprovalAsks(long TaskId, RequestApprovalForm? Request, IReadOnlyList<ResubmitForm> Again);
