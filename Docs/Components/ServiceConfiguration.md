# Service configuration

`ConfigurationStore` and `SystemdUnit` read the service's environment and rewrite the app's drop-in.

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

## Escaping

Values are written as `Environment="NAME=value"` with backslashes, quotes and tabs escaped and `%`
doubled to avoid specifier expansion. Control characters are rejected, so a value can never add a line
to a file systemd runs as root.
