using Hasana.Domain.Pins;

namespace Hasana.Application.Pins;

/// <summary>What pinning asks: what to pin and where in the menu.</summary>
public sealed class NewPinForm
{
    public PinSubject Subject { get; set; }

    /// <summary>What the Pin stands before; null for the end of the menu, where it also goes when that is not pinned.</summary>
    public PinSubject? Before { get; set; }

    /// <summary>A form that pins <paramref name="subject" /> at the end of the menu.</summary>
    public static NewPinForm Of(PinSubject subject) => new() { Subject = subject };

    /// <summary>A form that pins the project with <paramref name="projectId" /> at the end of the menu.</summary>
    public static NewPinForm OfProject(long projectId) => Of(new PinSubject(PinKind.Project, projectId));
}
