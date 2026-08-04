// Publishes this web app as a Tor hidden service.
//
//   dotnet user-secrets set "TorHttpOptions:ControlPassword" "your-password"
//   dotnet run
//
// The log prints the .onion address to open in Tor Browser.

var builder = WebApplication.CreateBuilder(args);

// Registers the hidden service over Tor's control port, and allows the resulting
// .onion address through host filtering.
builder.AddTorService();

var app = builder.Build();

app.MapGet("/", () => "Hello from a Tor hidden service!");
app.MapGet("/whoami", (HttpRequest request) => $"You reached me at {request.Host}");

// Serves only over Tor: binds one random loopback port and nothing else.
// Use app.Run() instead to also keep the app's normal endpoints.
await app.RunOverTorAsync();
