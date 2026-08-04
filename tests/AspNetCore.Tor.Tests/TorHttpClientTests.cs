using System.Net;
using System.Net.Sockets;
using System.Text;
using Microsoft.Extensions.DependencyInjection;

namespace AspNetCore.Tor.Tests;

// Verifies that requests really leave through the SOCKS proxy, with the .onion name
// handed to the proxy rather than resolved locally.
public class TorHttpClientTests : IDisposable
{
    private readonly TcpListener socks = new(IPAddress.Loopback, 0);
    private readonly List<string> requestedHosts = [];
    private readonly int originPort;
    private readonly TcpListener origin = new(IPAddress.Loopback, 0);

    public TorHttpClientTests()
    {
        // A minimal HTTP origin, so a proxied request has something to answer it.
        origin.Start();
        originPort = ((IPEndPoint)origin.LocalEndpoint).Port;
        _ = Task.Run(ServeOrigin);

        socks.Start();
        _ = Task.Run(ServeSocks);
    }

    private int SocksPort => ((IPEndPoint)socks.LocalEndpoint).Port;

    private IReadOnlyList<string> RequestedHosts
    {
        get { lock (requestedHosts) return requestedHosts.ToList(); }
    }

    private async Task ServeOrigin()
    {
        try
        {
            while (true)
            {
                var client = await origin.AcceptTcpClientAsync();
                _ = Task.Run(async () =>
                {
                    using (client)
                    {
                        var stream = client.GetStream();
                        var buffer = new byte[4096];
                        await stream.ReadAtLeastAsync(buffer, 1, throwOnEndOfStream: false);
                        const string body = "served through tor";
                        await stream.WriteAsync(Encoding.ASCII.GetBytes(
                            $"HTTP/1.1 200 OK\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n{body}"));
                    }
                });
            }
        }
        catch (Exception)
        {
            // Listener disposed.
        }
    }

    private async Task ServeSocks()
    {
        try
        {
            while (true)
            {
                var client = await socks.AcceptTcpClientAsync();
                _ = Task.Run(() => Tunnel(client));
            }
        }
        catch (Exception)
        {
            // Listener disposed.
        }
    }

    private async Task Tunnel(TcpClient client)
    {
        var stream = client.GetStream();
        var buffer = new byte[512];

        // Greeting: version, method count, methods. Answer "no authentication".
        await stream.ReadExactlyAsync(buffer, 0, 2);
        await stream.ReadExactlyAsync(buffer, 0, buffer[1]);
        await stream.WriteAsync(new byte[] { 0x05, 0x00 });

        // Connect request: version, command, reserved, address type.
        await stream.ReadExactlyAsync(buffer, 0, 4);
        var addressType = buffer[3];
        string host;
        if (addressType == 0x01)
        {
            await stream.ReadExactlyAsync(buffer, 0, 4);
            host = new IPAddress(buffer[..4]).ToString();
        }
        else if (addressType == 0x03)
        {
            await stream.ReadExactlyAsync(buffer, 0, 1);
            var length = buffer[0];
            await stream.ReadExactlyAsync(buffer, 0, length);
            host = Encoding.ASCII.GetString(buffer, 0, length);
        }
        else
        {
            host = $"atyp{addressType}";
        }
        await stream.ReadExactlyAsync(buffer, 0, 2);
        lock (requestedHosts) requestedHosts.Add(host);

        // Success, then splice the caller onto the origin.
        await stream.WriteAsync(new byte[] { 0x05, 0x00, 0x00, 0x01, 0, 0, 0, 0, 0, 0 });
        using var upstream = new TcpClient();
        await upstream.ConnectAsync(IPAddress.Loopback, originPort);
        var up = upstream.GetStream();
        await Task.WhenAny(stream.CopyToAsync(up), up.CopyToAsync(stream));
    }

    private TorHttpClient CreateClient(bool onionOnly = true) => new(new TorHttpOptions
    {
        SocksHost = "127.0.0.1",
        SocksPort = SocksPort,
        OnionOnly = onionOnly,
        Timeout = TimeSpan.FromSeconds(30),
    });

    private const string Onion = "testonionaddress0000000000000000000000000000000000000000.onion";

    [Fact]
    public async Task Sends_the_onion_hostname_to_the_proxy()
    {
        using var client = CreateClient();

        var body = await client.GetStringAsync($"http://{Onion}/");

        Assert.Equal("served through tor", body);
        // Handed over as a SOCKS5 domain name; resolving .onion locally would fail.
        Assert.Equal(Onion, Assert.Single(RequestedHosts));
    }

    [Fact]
    public async Task Refuses_clearnet_without_contacting_the_proxy()
    {
        using var client = CreateClient();

        await Assert.ThrowsAsync<HttpRequestException>(() => client.GetStringAsync("http://example.com/"));

        Assert.Empty(RequestedHosts);
    }

    [Fact]
    public async Task Allows_clearnet_when_the_restriction_is_lifted()
    {
        using var client = CreateClient(onionOnly: false);

        var body = await client.GetStringAsync("http://example.com/");

        Assert.Equal("served through tor", body);
        Assert.Equal("example.com", Assert.Single(RequestedHosts));
    }

    [Fact]
    public void Defaults_to_the_standard_tor_location()
    {
        // The parameterless constructor is the no-dependency-injection entry point, so
        // its defaults have to match a stock Tor install.
        using var client = new TorHttpClient();
        var defaults = new TorHttpOptions();

        Assert.Equal("127.0.0.1", defaults.SocksHost);
        Assert.Equal(9050, defaults.SocksPort);
        Assert.True(defaults.OnionOnly);
        Assert.Equal(defaults.Timeout, client.Timeout);
    }

    [Fact]
    public async Task Refuses_clearnet_by_default_when_constructed_directly()
    {
        using var client = new TorHttpClient();

        var error = await Assert.ThrowsAsync<HttpRequestException>(
            () => client.GetStringAsync("https://example.com/"));

        Assert.Contains("not a .onion address", error.Message);
    }

    [Fact]
    public void Is_an_HttpClient_and_honours_the_configured_timeout()
    {
        using var client = CreateClient();

        Assert.IsAssignableFrom<HttpClient>(client);
        Assert.Equal(TimeSpan.FromSeconds(30), client.Timeout);
    }

    [Fact]
    public async Task Is_resolvable_from_dependency_injection()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["TorHttpOptions:SocksHost"] = "127.0.0.1",
                ["TorHttpOptions:SocksPort"] = SocksPort.ToString(),
            }).Build());
        services.AddTorHttpClient();

        using var provider = services.BuildServiceProvider();
        var client = provider.GetRequiredService<TorHttpClient>();

        Assert.Equal("served through tor", await client.GetStringAsync($"http://{Onion}/"));
    }

    public void Dispose()
    {
        socks.Dispose();
        origin.Dispose();
        GC.SuppressFinalize(this);
    }
}
