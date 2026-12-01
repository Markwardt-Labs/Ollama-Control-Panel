# Architecture

This document explains the high-level design decisions behind the app - *why* it's built the way it
is, not the class-by-class mechanics of *how*.

## VS Code styling and a custom title bar

The app looks like the author's other desktop tools, which follow VS Code: dark only, the Dark+
colors, compact controls, an activity bar for navigation and a status bar that turns blue while
working and red after a failure. It does not follow the desktop's light or dark preference, which
keeps one palette to design and check.

The system title bar is replaced by the service bar, which saves height and avoids a light frame
around a dark window. The app therefore provides what the title bar and frame did: window buttons,
moving, double click to maximize and resize edges. It draws no system decorations at all, because
the bordered variant surrounds the window with a resize margin that rendered as a solid black band in
testing on a virtual display. Moving starts only once the pointer travels, since starting on the press lost double clicks
under Openbox.

## Unprivileged GUI, elevation per action

Running a whole GUI as root exposes every library in it to root, and often fails to reach the
display. Instead the app runs as the user and elevates single commands with `pkexec`, so the desktop's
own agent handles passwords and the app never sees one. The cost is one prompt per change, so an
apply does its writing, reload and restart in a single elevated command.

## systemctl and journalctl rather than D-Bus

The command line tools are stable, need no extra dependency, are easy to replace in tests and make
every privileged action easy to read in the authorization prompt and the system log.

## Programs are found on PATH only

Starting a program by bare name makes .NET look beside the executable and in the working directory
before `PATH`. For an app people run from a downloads folder that would let a stray file named
`systemctl` or `pkexec` stand in for the real one, so programs are resolved against `PATH` alone. What
runs as root is named by absolute path, since `pkexec` would otherwise take the program from the
user's `PATH`.

## A drop-in of its own

Editing the installed unit would be undone by Ollama upgrades, and editing someone's existing
drop-ins risks losing resource limits and comments. A separate drop-in only ever holds what was set in
the app, and deleting it undoes everything. The trade-off is that the app cannot remove a variable
another file sets; it can only override its value.

## Files as the source of truth for settings

The editors need to know which file set each value, to say what a blank field falls back to and to
warn when a later file wins. systemd's merged `Environment` property loses that, so the app reads the
unit files systemd lists. These show what applies after the next restart, not necessarily what a
running process started with.

## Polling

The app polls instead of subscribing because Ollama offers no change notifications. Each probe
appears as a request line in Ollama's journal while the app is open.

## Linux only

Service control is built on systemd, so a build for another platform would have nothing to control.
