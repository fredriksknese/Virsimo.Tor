// Fetches a hidden service through Tor's SOCKS proxy.
//
//   dotnet run                      fetches DuckDuckGo's onion service
//   dotnet run http://other.onion/  fetches something else
//
// Only needs Tor's SocksPort (9050); no control port and no password.

using AspNetCore.Tor;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

var builder = Host.CreateApplicationBuilder(args);

// Registers TorHttpClient, reading TorHttpOptions from configuration.
builder.Services.AddTorHttpClient();

using var host = builder.Build();
var tor = host.Services.GetRequiredService<TorHttpClient>();

var url = args.FirstOrDefault()
    ?? "http://duckduckgogg42xjoc72x3sjasowoarfbgcmvfimaftt6twagswzczad.onion/";

Console.WriteLine($"GET {url}");
try
{
    var response = await tor.GetAsync(url);
    var body = await response.Content.ReadAsStringAsync();
    Console.WriteLine($"  {(int)response.StatusCode} {response.ReasonPhrase}, {body.Length} bytes");
}
catch (HttpRequestException ex)
{
    Console.WriteLine($"  failed: {ex.Message}");
    Console.WriteLine("  Is Tor running with SocksPort 9050?");
}

// The client refuses anything that is not a .onion host, so a wrong or hostile URL
// cannot leave the hidden service network through an exit node.
Console.WriteLine();
Console.WriteLine("GET https://example.com/  (clearnet, expected to be refused)");
try
{
    await tor.GetStringAsync("https://example.com/");
    Console.WriteLine("  unexpectedly allowed");
}
catch (HttpRequestException ex)
{
    Console.WriteLine($"  refused: {ex.Message}");
}

// Set TorHttpOptions:OnionOnly to false, or configure it in code, to allow the clearnet:
//   builder.Services.AddTorHttpClient(options => options.OnionOnly = false);
