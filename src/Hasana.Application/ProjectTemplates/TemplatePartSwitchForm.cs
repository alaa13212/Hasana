namespace Hasana.Application.ProjectTemplates;

/// <summary>What switching a Rule of a project template on or off asks, or offering a Form of it.</summary>
public sealed class TemplatePartSwitchForm
{
    public long PartId { get; set; }

    public bool IsOn { get; set; }
}
