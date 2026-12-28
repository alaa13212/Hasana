using Hasana.Domain.Extensions;

namespace Hasana.Domain.Tests;

public sealed class ServerAddressTests
{
    [Theory]
    [InlineData(" https://github.example.com ", "https://github.example.com")]
    [InlineData("HTTPS://GitHub.com/", "https://github.com")]
    [InlineData("https://github.example.com:443", "https://github.example.com")]
    [InlineData("http://10.0.0.5:8080/", "http://10.0.0.5:8080")]
    [InlineData("https://[fd00::1]:8443", "https://[fd00::1]:8443")]
    public void A_bare_address_is_written_as_its_scheme_host_and_port(string typed, string server) => Assert.Equal(server, typed.AsServerAddress());

    [Theory]
    [InlineData("")]
    [InlineData("github.example.com")]
    [InlineData("ftp://github.example.com")]
    [InlineData("https://github.example.com/admin")]
    [InlineData("https://github.example.com//")]
    [InlineData("https://github.example.com?")]
    [InlineData("https://github.example.com/?a=b")]
    [InlineData("https://github.example.com#")]
    [InlineData("https://github.example.com/#part")]
    [InlineData("https://user@github.example.com")]
    [InlineData("https://user:word@github.example.com/")]
    [InlineData("https://@github.example.com")]
    public void An_address_with_more_than_that_is_none(string typed) => Assert.Null(typed.AsServerAddress());
}
