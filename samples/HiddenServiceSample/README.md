# HiddenServiceSample

A minimal API published as a Tor hidden service, using `AddTorService()` and
`RunOverTorAsync()`.

Needs Tor's **control port** — see [Setting up Tor](../../README.md#setting-up-tor).

```bash
dotnet user-secrets set "TorHttpOptions:ControlPassword" "your-password"
dotnet run
```

The log prints the address:

```text
info: AspNetCore.Tor.TorService[0]
      Tor service started at http://abcdef...xyz.onion -> 127.0.0.1:52431
```

Open it in Tor Browser. `/` returns a greeting and `/whoami` echoes the `Host` header
the request arrived with — the `.onion` address, which host filtering would otherwise
reject.

The address changes on every run unless you set `TorHttpOptions:PrivateKey`. Descriptors
take up to a minute to publish, so give it a moment before the first request.
