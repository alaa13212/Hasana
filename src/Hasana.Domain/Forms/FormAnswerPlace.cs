namespace Hasana.Domain.Forms;

/// <summary>What part of the task a question's answer fills.</summary>
public enum FormAnswerPlace
{
    /// <summary>No part of its own: the answer is written into the description, under the question.</summary>
    Unlinked,

    /// <summary>The text that opens the description, without the question.</summary>
    Description,

    /// <summary>A Custom field of the project.</summary>
    CustomField,

    /// <summary>The task's name.</summary>
    Name,

    /// <summary>The Requested date.</summary>
    RequestedDate,

    /// <summary>The task's Attachments.</summary>
    Attachments,
}
