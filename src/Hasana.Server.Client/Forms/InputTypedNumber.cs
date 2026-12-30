using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Hasana.Domain.Extensions;
using Microsoft.AspNetCore.Components.Forms;

namespace Hasana.Server.Client.Forms;

/// <summary>A number box that reads Western and Arabic digits, with or without separators between thousands.</summary>
public sealed class InputTypedNumber<TValue> : InputNumber<TValue>
{
    protected override bool TryParseValueFromString(string? value, [MaybeNullWhen(false)] out TValue result, [NotNullWhen(false)] out string? validationErrorMessage)
    {
        if (string.IsNullOrEmpty(value))
            return base.TryParseValueFromString(value, out result, out validationErrorMessage);

        if (value.ReadTyped<decimal>() is { } number)
            return base.TryParseValueFromString(number.ToInvariantString(), out result, out validationErrorMessage);

        result = default;
        validationErrorMessage = string.Format(CultureInfo.InvariantCulture, ParsingErrorMessage, DisplayName ?? FieldIdentifier.FieldName);
        return false;
    }
}
