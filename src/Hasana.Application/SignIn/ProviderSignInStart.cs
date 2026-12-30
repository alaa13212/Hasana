namespace Hasana.Application.SignIn;

/// <summary>A browser's request to sign in through the sign-in provider.</summary>
public sealed record ProviderSignInStart
{
    /// <summary>Where the provider sends the browser back to, under the address the browser reaches Hasana at.</summary>
    public const string CALLBACK_PATH = "sign-in/provider/callback";

    /// <summary>The address the browser reaches Hasana at, such as https://hasana.alnoor.example/.</summary>
    public string HasanaAddress { get; set; } = string.Empty;

    /// <summary>The path to go to once signed in, as <see cref="SignIn.ReturnPath" /> reads it; null for none.</summary>
    public string? ReturnPath { get; set; }

    /// <summary>
    ///     The address the provider sends the browser back to from Hasana at <paramref name="hasanaAddress" />, which a
    ///     workspace admin registers with the provider; null when <paramref name="hasanaAddress" /> is not an http or
    ///     https address.
    /// </summary>
    public static string? CallbackAddressFor(string hasanaAddress)
    {
        if (!Uri.TryCreate(hasanaAddress, UriKind.Absolute, out Uri? hasana) || (hasana.Scheme != Uri.UriSchemeHttps && hasana.Scheme != Uri.UriSchemeHttp))
            return null;

        return new Uri(new Uri(hasana.GetLeftPart(UriPartial.Path).TrimEnd('/') + "/"), CALLBACK_PATH).AbsoluteUri;
    }
}
