using System.Diagnostics.CodeAnalysis;
using Hasana.Domain.Extensions;
using Microsoft.AspNetCore.Components.Forms;

namespace Hasana.Server.Client.Forms;

/// <summary>A number box that also reads Arabic digits.</summary>
public sealed class InputTypedNumber<TValue> : InputNumber<TValue>
{
    protected override bool TryParseValueFromString(string? value, [MaybeNullWhen(false)] out TValue result, [NotNullWhen(false)] out string? validationErrorMessage) =>
        base.TryParseValueFromString(value?.ToWesternNumber(), out result, out validationErrorMessage);
}
