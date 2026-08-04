using System.Net;
using System.Net.Sockets;

namespace AspNetCore.Tor.Tests;

// Stands in for the Tor daemon's control port, so the hidden service lifecycle can be
// tested without a running Tor.
internal sealed class StubTorControlPort : IDisposable
{
    private readonly TcpListener listener;
    private readonly List<string> commands = [];

    public StubTorControlPort(string serviceId = "testonionaddress")
    {
        ServiceId = serviceId;
        listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        Port = ((IPEndPoint)listener.LocalEndpoint).Port;
        _ = Task.Run(Accept);
    }

    public int Port { get; }

    public string ServiceId { get; }

    public IReadOnlyList<string> Commands
    {
        get { lock (commands) return commands.ToList(); }
    }

    private async Task Accept()
    {
        try
        {
            using var client = await listener.AcceptTcpClientAsync();
            var stream = client.GetStream();
            var reader = new StreamReader(stream);
            var writer = new StreamWriter(stream) { AutoFlush = true };
            string? line;
            while ((line = await reader.ReadLineAsync()) != null)
            {
                lock (commands) commands.Add(line);
                if (line.StartsWith("ADD_ONION"))
                {
                    // A multi-line reply, so the '-' continuation handling is exercised.
                    await writer.WriteAsync(
                        $"250-ServiceID={ServiceId}\r\n250-PrivateKey=ED25519-V3:secret\r\n250 OK\r\n");
                }
                else if (line.StartsWith("GETINFO"))
                {
                    await writer.WriteAsync("250-uptime=1234\r\n250 OK\r\n");
                }
                else
                {
                    await writer.WriteAsync("250 OK\r\n");
                }
            }
        }
        catch (Exception)
        {
            // The listener was disposed, or the client hung up. Nothing to do.
        }
    }

    public void Dispose() => listener.Dispose();
}
