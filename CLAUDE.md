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

## Verification

The Definition of done's steps, which CI runs. Changes that reach the radio or the CCU are also
tested by the user on the hardware, as the checklist in the PR's description.

## Versioning

None yet: the service is deployed from `main`.
