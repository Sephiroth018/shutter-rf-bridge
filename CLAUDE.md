# CLAUDE.md — shutter-rf-bridge

@.claude/shared/general.md

@.claude/shared/csharp.md

# Project

## Environment

- **The Pi is on Wi-Fi only**, reached through RDP or SSH.
- **Logs persist on the SD card**, so the service logs only real events at info level, never in
  loops.
- **The repository is public, so house values stay out of it:** the remote's ID, IP addresses, the
  coordinates and which channel moves which shutter. They live in the settings file on the Pi and
  in the CCU (the OpenCCU instance that calls the service).
- **Hardware suggestions are plug-only:** no soldering, cutting or modifying cases.

## GeoSphere's station measurements

Confirmed in the running API (`/station/current/tawes-v1-10min`) on 2026-12-08:

- **The gauge's resolution is 0.1 mm.** In steady drizzle a station reads `RR` 0.0 with `RRM` 10:
  the detector is the signal, the gauge stays below its resolution.
- **A value is available less than 5 minutes after its 10-minute mark**, and the endpoint answers
  quickly, unlike the nowcast's.
- **A station that dropped out** shows up with a timestamp a day old, or not at all.

## Testing

Three kinds of tests, kept apart:

- **Unit** (`ShutterRfBridge.Tests/Unit/`): one class or a few together, without starting the
  service.
- **Integration** (`ShutterRfBridge.Tests/Integration/`): the whole service in-process, with
  GeoSphere, the radio and NLog replaced. They cover routing, validation and wiring.
- **End-to-end** (`ShutterRfBridge.EndToEndTests/`): the whole service over real HTTP to a local
  server that plays GeoSphere, and the only tests with the real NLog. They cover one good path, one
  error path and what other tests can't reach.

`ShutterRfBridge.Tests.Common` holds only the test support that both test projects use.

Exceptions to the shared testing rules:

- **The end-to-end tests use HTTP on the loopback address and a hand-written server**, because a
  substituted handler can't break off a connection.
- **The end-to-end project measures no coverage:** its tests run lines without checking them
  closely. Unit and integration tests count, since only the integration tests cover `Program` and
  the controllers' routes.
- **`ShutterRfBridge` grants `InternalsVisibleTo` beyond its own test project**: to the end-to-end
  project, whose tests replace internal services, and to `ShutterRfBridge.Tests.Common`, whose
  `BridgeApplication` uses internal types. The latter grants it to both test projects in turn.
- **`Unit/` and `Integration/` come above the folders that mirror the production project.** The
  integration tests stay in `ShutterRfBridge.Tests` because they test one project; the shared rule's
  `<Solution>.IntegrationTests` is for tests spanning several.

The end-to-end tests' server:

- **Its answers are recordings, never edited**, and made for public places only. The tests don't
  notice GeoSphere changing its API.
- **WireMock.Net can't play the server:** it can't break off a body (tried with 2.36.0).

## Verification

The Definition of done's steps, which CI runs. The tests run with `--configuration Release`: in Debug,
coverage is below the threshold. Changes that reach the radio or the CCU are also tested by the user
on the hardware, as the checklist in the PR's description.

## Versioning

None yet: the service is deployed from `main`.
