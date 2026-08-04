using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;

namespace AspNetCore.Tor.Tests;

// Drives a real Kestrel host through RunOverTorAsync against a stubbed control port.
public class HiddenServiceLifecycleTests
{
    private static WebApplication BuildApp(StubTorControlPort tor, string allowedHosts = "127.0.0.1")
    {
        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["AllowedHosts"] = allowedHosts,
            ["TorHttpOptions:ControlHost"] = "127.0.0.1",
            ["TorHttpOptions:ControlPort"] = tor.Port.ToString(),
            ["TorHttpOptions:ControlPassword"] = "pw",
        });
        // An endpoint RunOverTorAsync is expected to discard.
        builder.WebHost.UseUrls("http://127.0.0.1:5399");
        builder.AddTorService();

        var app = builder.Build();
        app.MapGet("/", () => "hello");
        return app;
    }

    private static async Task<string> WaitForOnionAddress(WebApplication app)
    {
        var onionHost = app.Services.GetRequiredService<TorOnionHost>();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        while (onionHost.Address == null)
        {
            timeout.Token.ThrowIfCancellationRequested();
            await Task.Delay(25, timeout.Token);
        }
        return onionHost.Address;
    }

    [Fact]
    public async Task Publishes_the_app_on_the_port_it_actually_bound()
    {
        using var tor = new StubTorControlPort();
        var app = BuildApp(tor);
        using var cts = new CancellationTokenSource();

        var run = app.RunOverTorAsync(cts.Token);
        await WaitForOnionAddress(app);

        var boundPort = new Uri(Assert.Single(app.Urls)).Port;
        Assert.NotEqual(5399, boundPort);
        Assert.Contains(tor.Commands, c => c == $"ADD_ONION NEW:BEST Port=80,127.0.0.1:{boundPort}");

        cts.Cancel();
        await run;
    }

    [Fact]
    public async Task Accepts_the_onion_host_header_but_not_others()
    {
        using var tor = new StubTorControlPort();
        var app = BuildApp(tor);
        using var cts = new CancellationTokenSource();

        var run = app.RunOverTorAsync(cts.Token);
        var address = await WaitForOnionAddress(app);
        var baseUrl = app.Urls.Single();

        using var http = new HttpClient();

        async Task<System.Net.HttpStatusCode> Get(string host)
        {
            var request = new HttpRequestMessage(HttpMethod.Get, baseUrl + "/");
            request.Headers.Host = host;
            return (await http.SendAsync(request)).StatusCode;
        }

        // Without the host filtering fix these are all "400 Bad Request - Invalid Hostname".
        Assert.Equal(System.Net.HttpStatusCode.OK, await Get(address));
        Assert.Equal(System.Net.HttpStatusCode.OK, await Get(address + ":80"));
        Assert.Equal(System.Net.HttpStatusCode.OK, await Get(address.ToUpperInvariant()));
        // The configured host still works, and an unrelated onion still does not.
        Assert.Equal(System.Net.HttpStatusCode.OK, await Get("127.0.0.1"));
        Assert.Equal(System.Net.HttpStatusCode.BadRequest, await Get("someone-else.onion"));

        cts.Cancel();
        await run;
    }

    [Fact]
    public async Task Removes_the_hidden_service_on_shutdown()
    {
        using var tor = new StubTorControlPort();
        var app = BuildApp(tor);
        using var cts = new CancellationTokenSource();

        var run = app.RunOverTorAsync(cts.Token);
        await WaitForOnionAddress(app);
        Assert.DoesNotContain(tor.Commands, c => c.StartsWith("DEL_ONION"));

        cts.Cancel();
        await run;

        Assert.Contains($"DEL_ONION {tor.ServiceId}", tor.Commands);
    }

    [Fact]
    public async Task Authenticates_before_registering()
    {
        using var tor = new StubTorControlPort();
        var app = BuildApp(tor);
        using var cts = new CancellationTokenSource();

        var run = app.RunOverTorAsync(cts.Token);
        await WaitForOnionAddress(app);

        Assert.StartsWith("AUTHENTICATE ", tor.Commands[0]);
        Assert.StartsWith("ADD_ONION ", tor.Commands[1]);

        cts.Cancel();
        await run;
    }

    [Fact]
    public async Task Requires_AddTorService()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        var app = builder.Build();

        var error = Assert.Throws<InvalidOperationException>(() =>
        {
            _ = app.RunOverTorAsync();
        });

        Assert.Contains("AddTorService", error.Message);
    }
}
