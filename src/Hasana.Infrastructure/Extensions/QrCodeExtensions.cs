using Hasana.Application.AuthenticatorCodes;
using Generated = Net.Codecrete.QrCodeGenerator.QrCode;

namespace Hasana.Infrastructure.Extensions;

internal static class QrCodeExtensions
{
    /// <summary>The white modules a camera needs on each side of a QR code.</summary>
    private const int MARGIN = 4;

    /// <summary>The QR code a camera reads <paramref name="text" /> from.</summary>
    public static QrCode ToQrCode(this string text)
    {
        Generated code = Generated.EncodeText(text, Generated.Ecc.Medium);
        return new QrCode(code.Size + 2 * MARGIN, code.ToGraphicsPath(MARGIN));
    }
}
