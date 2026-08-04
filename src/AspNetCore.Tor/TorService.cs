using System.Net.Sockets;
using System.Text;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.Options;

namespace AspNetCore.Tor;


internal class TorService(
    IOptions<TorHttpOptions> options,
    ILogger<TorService> logger,
    TorOnionHost onionHost,
    IServer server,
    IHostApplicationLifetime lifetime) : BackgroundService
{
    private TorHttpOptions Options { get; set; } = options.Value;
    private TcpClient? controlClient = null;
    private StreamReader? reader = null;
    private StreamWriter? writer = null;
    private string? serviceId = null;
    // A reply line is "<3 digit code><separator><text>", where the separator is
    // '-' for a mid line, '+' for a line followed by a data block, and ' ' for the
    // final line of the reply. See the Tor control protocol spec, section 2.3.
    private static (int Code, char Separator, string Text) ParseLine(string line)
    {
        if (line.Length < 3 || !int.TryParse(line.AsSpan(0, 3), out int code))
        {
            throw new Exception($"Invalid response from Tor control port: {line}");
        }
        if (line.Length == 3)
        {
            return (code, ' ', "");
        }
        var separator = line[3];
        if (separator != ' ' && separator != '-' && separator != '+')
        {
            throw new Exception($"Invalid response separator from Tor control port: {line}");
        }
        return (code, separator, line.Substring(4));
    }

    // Reads the body of a '+' reply line: raw lines until a line containing only a
    // period. Lines that start with a period are escaped with an extra one.
    private static async Task<string> ReadDataBlock(StreamReader reader)
    {
        var data = new StringBuilder();
        while (true)
        {
            var line = await reader.ReadLineAsync();
            if (line == null)
            {
                throw new Exception("Unterminated data block from Tor control port.");
            }
            if (line == ".")
            {
                return data.ToString();
            }
            if (line.StartsWith('.'))
            {
                line = line.Substring(1);
            }
            if (data.Length > 0)
            {
                data.Append('\n');
            }
            data.Append(line);
        }
    }

    internal static async Task<TorResponse> ReadReply(StreamReader reader)
    {
        var lines = new List<string>();
        int code;
        while (true)
        {
            var line = await reader.ReadLineAsync();
            if (line == null)
            {
                throw new Exception("No response from Tor control port.");
            }
            var (lineCode, separator, text) = ParseLine(line);
            code = lineCode;
            if (separator == '+')
            {
                var data = await ReadDataBlock(reader);

                lines.Add(text.Length == 0 || text.EndsWith('=') ? text + data : text + "\n" + data);
            }
            else
            {
                lines.Add(text);
            }
            if (separator == ' ')
            {
                return new TorResponse(code, lines.ToArray());
            }
        }
    }

    private async Task<TorResponse> ParseResponse(StreamReader reader)
    {
        while (true)
        {
            var response = await ReadReply(reader);
            // 6xx replies are asynchronous events that can arrive at any time; they
            // are not the answer to the command we sent, so keep reading.
            if (response.Code >= 600 && response.Code < 700)
            {
                logger.LogDebug($"Ignoring asynchronous Tor event: {string.Join(" / ", response.Lines)}");
                continue;
            }
            return response;
        }
    }

    public async Task AuthenticateAsync(string controlAddress, string controlPassword)
    {
        if (controlClient == null || !controlClient.Connected)
        {
            controlClient = new TcpClient();
            await controlClient.ConnectAsync(controlAddress, Options.ControlPort);
            if (!controlClient.Connected)
            {
                throw new Exception("Failed to connect to Tor control port.");
            }
            var stream = controlClient.GetStream();
            reader = new StreamReader(stream);
            writer = new StreamWriter(stream) { AutoFlush = true };
        }
        if (writer == null || reader == null)
        {
            throw new Exception("Tor control port not initialized.");
        }

        await writer.WriteLineAsync($"AUTHENTICATE \"{controlPassword}\"");
        logger.LogInformation($"Sent AUTHENTICATE command to Tor control port.");
        var response = await ParseResponse(reader);
        if (!response.IsSuccess())
        {
            throw new Exception($"Failed to authenticate with Tor control port: {response.Code}");
        }
    }
    private async Task<TorResponse> SendCommand(string command)
    {
        if (writer == null || reader == null)
        {
            throw new Exception("Tor control port not initialized.");
        }
        await writer.WriteLineAsync(command);
        var response = await ParseResponse(reader);
        return response;

    }
    // Asks the OS for a free port by binding to port 0 and reading back what it
    // picked. The port is released again, so it has to be bound promptly.
    public static int GetUnusedPort()
    {
        var listener = new TcpListener(System.Net.IPAddress.Loopback, 0);
        listener.Start();
        var port = ((System.Net.IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }
    public async Task<string> RegisterAsync(string base64key, int port)
    {
        var response = await SendCommand($"ADD_ONION ED25519-V3:{base64key} Flags=DiscardPK Port=80,127.0.0.1:{port}");
        serviceId = response.LineValueOnly("ServiceID=");
        return serviceId + ".onion";
    }
    public async Task<(string Address, string PrivateKey)> RegisterNewPK(int port)
    {
        var response = await SendCommand($"ADD_ONION NEW:BEST Port=80,127.0.0.1:{port}");
        serviceId = response.LineValueOnly("ServiceID=");
        var privateKey = response.LineValueOnly("PrivateKey=");
        return (serviceId + ".onion", privateKey);
    }

    // Takes the hidden service down, so its address stops being published once nothing
    // is serving it. Tor also drops services when the control connection closes, but
    // that is only reliable if the connection is actually torn down.
    private async Task RemoveOnion()
    {
        if (serviceId == null)
        {
            return;
        }
        try
        {
            var response = await SendCommand($"DEL_ONION {serviceId}");
            if (response.IsSuccess())
            {
                logger.LogInformation($"Removed hidden service {serviceId}.onion");
            }
            else
            {
                logger.LogWarning($"Failed to remove hidden service {serviceId}.onion: {response.Code}");
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning($"Error removing hidden service {serviceId}.onion: {ex.Message}");
        }
        finally
        {
            serviceId = null;
        }
    }

    // Waits until Kestrel has bound its endpoints, so the port the hidden service is
    // pointed at is the port the app is really listening on.
    private async Task WaitForApplicationStarted(CancellationToken stoppingToken)
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var registration = lifetime.ApplicationStarted.Register(() => started.TrySetResult());
        await started.Task.WaitAsync(stoppingToken);
    }

    private int GetLocalPort()
    {
        if (Options.LocalPort != 0)
        {
            return Options.LocalPort;
        }
        var addresses = server.Features.Get<IServerAddressesFeature>()?.Addresses ?? [];
        foreach (var serverAddress in addresses)
        {
            // Tor connects to the hidden service target in plain HTTP, so an https
            // endpoint is no use as a target even though the app is listening on it.
            if (Uri.TryCreate(serverAddress, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttp)
            {
                return uri.Port;
            }
        }
        throw new Exception(
            "Could not determine which local port to publish over Tor. Add an http:// endpoint " +
            $"or set TorHttpOptions:LocalPort. Server addresses: {string.Join(", ", addresses)}");
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await WaitForApplicationStarted(stoppingToken);
        var port = GetLocalPort();

        string address,privateKey;
            await AuthenticateAsync(Options.ControlHost, Options.ControlPassword);
        if (Options.PrivateKey != "")
        {
            address = await RegisterAsync(Options.PrivateKey, port);
        }
        else
        {
            (address, privateKey) = await RegisterNewPK(port);
            logger.LogInformation($"New hidden service private key: {privateKey}");
        }
        // Lets host filtering accept the .onion Host header; without this every request
        // over Tor is answered with "Bad Request - Invalid Hostname".
        onionHost.SetAddress(address);
        logger.LogInformation($"Tor service started at http://{address} -> 127.0.0.1:{port}");

        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                await Task.Delay(60000, stoppingToken); // 1 minute
                try
                {
                    var response = await SendCommand("GETINFO uptime");
                    logger.LogDebug($"Tor uptime: {response.LineValueOnly("uptime=")} seconds");
                    if (!response.IsSuccess())
                    {
                        logger.LogWarning($"Failed to keep Tor alive: {response.Code}");
                    }
                }
                catch (Exception ex)
                {
                    logger.LogError($"Error keeping Tor alive: {ex.Message}");
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Shutting down.
        }
        finally
        {
            await RemoveOnion();
            controlClient?.Dispose();
        }
    }
}
