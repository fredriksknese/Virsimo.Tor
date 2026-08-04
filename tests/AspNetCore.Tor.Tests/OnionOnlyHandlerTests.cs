namespace AspNetCore.Tor.Tests;

// The .onion restriction is what keeps a wrong or hostile URL from leaving the hidden
// service network through Tor's exit nodes, so the edge cases matter.
public class OnionOnlyHandlerTests
{
    [Theory]
    [InlineData("http://abcdefghijkl.onion/")]
    [InlineData("http://ABCDEFGHIJKL.ONION/")]
    [InlineData("https://abcdefghijkl.onion/deep/path?q=1")]
    [InlineData("http://sub.abcdefghijkl.onion/")]
    [InlineData("http://abcdefghijkl.onion:8080/")]
    public void Allows_onion_addresses(string url) =>
        Assert.True(OnionOnlyHandler.IsOnionAddress(new Uri(url)));

    [Theory]
    [InlineData("http://example.com/")]
    [InlineData("https://example.com/")]
    [InlineData("http://example.com/x.onion")]      // the path cannot fake the host
    [InlineData("http://onion.example.com/")]
    [InlineData("http://onion/")]                   // needs the dot
    [InlineData("http://notonion/")]
    [InlineData("http://93.184.216.34/")]
    [InlineData("http://[::1]/")]
    public void Blocks_everything_else(string url) =>
        Assert.False(OnionOnlyHandler.IsOnionAddress(new Uri(url)));

    [Fact]
    public void Blocks_a_null_uri() => Assert.False(OnionOnlyHandler.IsOnionAddress(null));

    [Fact]
    public void Blocks_a_unicode_lookalike_host()
    {
        // U+2024 ONE DOT LEADER instead of a full stop.
        var uri = new Uri("http://example․onion/");

        Assert.False(OnionOnlyHandler.IsOnionAddress(uri));
    }

    [Fact]
    public async Task Throws_without_sending_the_request()
    {
        var reachedInner = false;
        var handler = new OnionOnlyHandler(new StubHandler(() => reachedInner = true));
        using var client = new HttpClient(handler);

        var error = await Assert.ThrowsAsync<HttpRequestException>(
            () => client.GetAsync("http://example.com/"));

        Assert.Contains("not a .onion address", error.Message);
        Assert.False(reachedInner);
    }

    [Fact]
    public async Task Passes_onion_requests_through()
    {
        var reachedInner = false;
        var handler = new OnionOnlyHandler(new StubHandler(() => reachedInner = true));
        using var client = new HttpClient(handler);

        await client.GetAsync("http://abcdefghijkl.onion/");

        Assert.True(reachedInner);
    }

    private sealed class StubHandler(Action onSend) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            onSend();
            return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK));
        }
    }
}
