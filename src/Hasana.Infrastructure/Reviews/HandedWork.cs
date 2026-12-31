using Hasana.Domain.Attachments;
using Hasana.Domain.Reviews;

namespace Hasana.Infrastructure.Reviews;

/// <summary>What an Expected deliverable is handed over as: an attachment of its task, or an approved Deliverable of it, whose reviewers and rounds are loaded; neither for one that was only marked delivered.</summary>
internal readonly record struct HandedWork(Attachment? Attachment = null, Deliverable? Deliverable = null);
