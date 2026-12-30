namespace Hasana.Infrastructure.Attachments;

/// <summary>The texts people write that may show pictures and mention people.</summary>
internal static class WrittenTexts
{
    /// <summary>The query that reads each text as it stands, without what it said before, as <c>body</c>, and whether it is unposted as <c>is_in_draft</c>.</summary>
    public const string QUERY =
        """
        SELECT description AS body, false AS is_in_draft FROM tasks
        UNION ALL SELECT body, false FROM comments
        UNION ALL SELECT text, true FROM drafts
        UNION ALL SELECT next_steps, true FROM drafts
        UNION ALL SELECT description, false FROM private_notes
        UNION ALL SELECT description, false FROM goals
        UNION ALL SELECT current_progress, false FROM goal_status_updates
        UNION ALL SELECT next_steps, false FROM goal_status_updates
        UNION ALL SELECT description, false FROM projects
        UNION ALL SELECT current_progress, false FROM status_updates
        UNION ALL SELECT next_steps, false FROM status_updates
        UNION ALL SELECT body, false FROM status_update_comments
        UNION ALL SELECT why, false FROM recorded_decisions
        UNION ALL SELECT context, false FROM decision_rounds
        UNION ALL SELECT answer, false FROM decision_rounds
        UNION ALL SELECT comment, false FROM review_verdicts
        UNION ALL SELECT comment, false FROM rule_actions
        UNION ALL SELECT introduction, false FROM forms
        UNION ALL SELECT description, false FROM project_templates
        UNION ALL SELECT content::text, false FROM project_template_parts
        UNION ALL SELECT description, false FROM task_template_tasks
        """;

    /// <summary>As <see cref="QUERY" />, with what the descriptions of tasks, projects, goals and templates and the reasons of Recorded decisions said before too.</summary>
    public const string QUERY_WITH_HISTORY =
        $"""
        {QUERY}
        UNION ALL SELECT before, false FROM description_revisions
        UNION ALL SELECT after, false FROM description_revisions
        UNION ALL SELECT before, false FROM project_description_revisions
        UNION ALL SELECT after, false FROM project_description_revisions
        UNION ALL SELECT before, false FROM goal_description_revisions
        UNION ALL SELECT after, false FROM goal_description_revisions
        UNION ALL SELECT before, false FROM template_description_changes
        UNION ALL SELECT after, false FROM template_description_changes
        UNION ALL SELECT from_why, false FROM recorded_decision_changes
        """;
}
