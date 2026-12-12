namespace Hasana.Application.Validation;

/// <summary>A form with parts that carry rules of their own, checked along with it.</summary>
public interface ICompositeForm
{
    IEnumerable<object> Parts { get; }
}
