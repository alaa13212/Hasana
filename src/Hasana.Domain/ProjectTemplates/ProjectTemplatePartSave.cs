namespace Hasana.Domain.ProjectTemplates;

/// <summary>What a <see cref="ProjectTemplatePart" /> is to hold, saved by the person with <paramref name="PersonId" />.</summary>
public readonly record struct ProjectTemplatePartSave(string Content, long PersonId, DateTimeOffset At);
