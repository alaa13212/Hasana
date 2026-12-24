using Hasana.Domain.Forms;

namespace Hasana.Application.Forms;

/// <summary>What a question is linked to: a part of the task, with the id of the Custom field when it is one.</summary>
public readonly record struct FormAnswerLink(FormAnswerPlace Place, long? CustomFieldId = null);
