# Service configuration

`ConfigurationStore`, `SettingsValidator` and `SystemdUnit` read the service's environment, refuse
settings that would not work and rewrite the app's drop-in.

## Which value wins

systemd applies the main unit first, then drop-ins in file name order, with later assignments winning
and an empty `Environment=` clearing earlier ones. Files before the managed drop-in provide inherited
values; files after it shadow it. The managed drop-in's position comes from its name, because it is
missing from `DropInPaths` until it exists and systemd has reloaded.

`EnvironmentFile=` and `UnsetEnvironment=` are not evaluated; they produce a warning.

## Protecting hand edits

Apply rewrites the whole managed file, so it is refused when that file holds anything other than
non-empty `Environment=` lines in `[Service]`, or cannot be read. It is also disabled when the
configuration could not be read, since empty editors would otherwise erase the file. Comments in the
managed file are not preserved.

## The elevated script

The new content travels on standard input rather than through a temporary file that another process
could swap before root reads it. The script writes beside the target and renames, so systemd never
sees a half written drop-in (it ignores names not ending in `.conf`). It keeps a `.bak` copy, removes
the drop-in when the content is empty, reloads systemd and optionally uses `try-restart`, which leaves
a stopped service stopped.

A successful `try-restart` does not prove Ollama stayed up: a bad value can make it exit just after
starting, which then shows in the service state and journal.

## Refusing settings that would not work

Ollama accepts almost any text and then crashes, fails every load or quietly does something else, so
the app checks values itself. A value is refused when it would:

- stop the server starting (an origin the web library rejects, a models path that is not absolute, a
  port the service account may not use);
- break at run time (a quantized K/V cache with flash attention off, an unknown cache type, an empty
  request queue, which can deadlock the scheduler);
- be silently ignored or reversed (a malformed number, duration or port, or a switch such as `off`,
  which Ollama reads as on).

Combinations are judged on the values that end up in effect across all unit files. A problem blocks
only if a value being applied is part of it; otherwise it is a warning, so a fault elsewhere never
prevents unrelated changes or removing the drop-in. A bad value being written is refused even if a
later file currently hides it. The editors show problems as you type, and `Apply` checks again against
freshly read files, both before the confirmation and in `ConfigurationStore`.

The rules mirror how Ollama 0.40.13 and its bundled llama.cpp (b11963) parse these variables, so they
need rechecking when Ollama changes. Failures that depend on hardware, the model or the file system
are not predicted: whether flash attention is supported, whether a model's shape suits a cache type,
whether a models directory is accessible, and whether an address exists and its port is free.

## Escaping

Values are written as `Environment="NAME=value"` with backslashes, quotes and tabs escaped and `%`
doubled to avoid specifier expansion. Control characters are rejected, so a value can never add a line
to a file systemd runs as root.
