namespace Hasana.Domain.Reviews;

/// <summary>How an Expected deliverable names who is to approve it.</summary>
public enum ExpectedApproverKind
{
    Person,

    Team,

    /// <summary>Whoever asks for the work of the task as it is handed over.</summary>
    Asker,

    /// <summary>Whoever fills a Template role, in a Task template or Rule of a project template.</summary>
    Role,

    /// <summary>Somebody whom the person handing it over names.</summary>
    Somebody,
}
