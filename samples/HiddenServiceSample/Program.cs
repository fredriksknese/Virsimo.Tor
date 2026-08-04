using AspNetCore.Tor;

var builder = WebApplication.CreateBuilder(args);

// Publishes this app as a hidden service, and lets its .onion Host header through.
builder.AddTorService();

// An HttpClient for calling other hidden services. Refuses non-.onion addresses.
builder.Services.AddTorHttpClient();

var app = builder.Build();

app.MapGet("/", () => "Hello from a Tor hidden service!");

// Fetches another hidden service through Tor, to show the client working.
app.MapGet("/fetch", async (TorHttpClient tor, string url) => await tor.GetStringAsync(url));

// Serves only over Tor: binds a random loopback port and nothing else.
await app.RunOverTorAsync();
