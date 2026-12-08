# CLAUDE.md — shutter-rf-bridge

Three parts: **General** applies to any project, **C#** to any C# project, **Project** to this one
only; where it overrides a General or C# rule, it wins. General and C# are the shared files
imported below. Instructions never go in HTML comments; they're stripped before this file is
loaded.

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

- **`RR` is the millimetres of the last 10 minutes**, at a resolution of 0.1 mm; `RRM` is the minutes
  of those 10 in which the station's rain detector was active. In steady drizzle a station reads
  `RR` 0.0 with `RRM` 10: the detector is the signal, the gauge stays below its resolution.
- **A value is available less than 5 minutes after its 10-minute mark**, and the endpoint answers
  quickly, unlike the nowcast's.
- **`RR` and `RRM` are each `null` on their own:** some active stations have no rain gauge and answer
  `null` for both.
- **With several stations, `timestamps` is the union of all stations' times**, each station's values
  padded with `null`. A station that dropped out shows up with a timestamp a day old, or not at all.
- **An unknown station ID fails the whole request** with HTTP 400 and a `detail` naming the IDs, so
  one wrong ID switches off every station in the request.

## Verification

The Definition of done's steps, which CI runs. Changes that reach the radio or the CCU are also
tested by the user on the hardware, as the checklist in the PR's description.

## Versioning

None yet: the service is deployed from `main`.
