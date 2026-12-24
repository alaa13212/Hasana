namespace Hasana.Domain.Forms;

/// <summary>An option of a question, apart from its words: what the conditions of later questions name it by, which answer to a yes or no question it is, and the option of a Dropdown field it sets.</summary>
public readonly record struct FormOptionShape(Guid Key, bool? IsYes, long? FieldOptionId = null);
