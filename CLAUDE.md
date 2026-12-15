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

- **Exception to the shared testing rules:** the end-to-end tests of the rain use HTTP on the
  loopback address and a hand-written server that plays GeoSphere, because a substituted handler
  can't break off a connection. They cover one good path, one error path and what other tests can't
  reach.
- **The server's answers are recordings, never edited**, and made for public places only. The tests
  don't notice GeoSphere changing its API.
- **WireMock.Net can't play the server:** it can't break off a body (tried with 2.36.0).

## Verification

The Definition of done's steps, which CI runs. Changes that reach the radio or the CCU are also
tested by the user on the hardware, as the checklist in the PR's description.

## Versioning

None yet: the service is deployed from `main`.
