# Changelog

All notable changes to this project are documented here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and versions follow
[Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [0.3.1] - 2026-08-04

### Changed

- Package author is now `Fredrik Karlsson`, matching the copyright holder.
- CI and publish workflows use `actions/checkout@v7` and `actions/setup-dotnet@v6`,
  clearing the Node 20 deprecation warning.

## [0.3.0] - 2026-08-04

### Added

- Publishing to NuGet.org from GitHub Actions with Trusted Publishing (OIDC), so no
  long-lived API key is stored. Triggered by pushing a `v*` tag.

### Removed

- The API-key based release workflow, superseded by Trusted Publishing.

### Changed

- The samples' `UserSecretsId` values now match the package name.

## [0.2.0] - 2026-08-04

### Changed

- Renamed the package and root namespace from `AspNetCore.Tor` to `Virsimo.Tor`.
  The public API (`AddTorService`, `RunOverTorAsync`, `AddTorHttpClient`, `TorHttpClient`)
  is unchanged; update `using AspNetCore.Tor;` to `using Virsimo.Tor;`.

## [0.1.0-preview.1] - 2026-08-04

First preview. The API may still change between preview releases.

### Added

- `builder.AddTorService()` — publishes the application as a Tor hidden service:
  authenticates to the control port, issues `ADD_ONION` at startup and `DEL_ONION`
  on shutdown.
- `app.RunOverTorAsync()` — serves only over Tor, on a random loopback port.
- `services.AddTorHttpClient()` — registers `TorHttpClient`, an `HttpClient` that
  routes through Tor's SOCKS proxy and, by default, refuses any host that is not
  `.onion`.
- `services.AddTorHttpClient<TClient>()` — the same proxy and restriction for an
  `IHttpClientFactory` typed client.
- `new TorHttpClient()` — a parameterless constructor using Tor's default location,
  `127.0.0.1:9050`, for use without dependency injection.
- The `.onion` address is added to `HostFilteringOptions.AllowedHosts` at runtime,
  so requests over Tor are no longer answered with
  `Bad Request - Invalid Hostname`.
- The published port is read from `IServerAddressesFeature` after startup, so the
  hidden service always points at the port the application actually bound.
- Tor control protocol replies are parsed per control-spec §2.3: `-` continuation
  lines, `+` data blocks with dot-stuffing, and `6xx` asynchronous events skipped.
