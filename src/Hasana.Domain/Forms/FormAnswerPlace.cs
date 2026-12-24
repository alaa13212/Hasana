namespace Hasana.Domain.Forms;

/// <summary>What part of the task a question's answer fills.</summary>
public enum FormAnswerPlace
{
    /// <summary>The description, under the question.</summary>
    Description,

    /// <summary>The task's name.</summary>
    Name,

    /// <summary>The Requested date.</summary>
    RequestedDate,

    /// <summary>The task's Attachments.</summary>
    Attachments,
}
