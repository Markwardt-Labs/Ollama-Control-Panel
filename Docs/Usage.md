# Usage

## Finding your way around

The icons on the left open Models, Loaded models (with a count of those in memory), Service settings,
Logs and, at the bottom, Preferences; hover over one for its name. Drag the top bar to move the
window, double click it to maximize, and drag any window edge to resize.

## Controlling the service

Use Start, Stop, Restart and Enable/Disable at boot in the top bar. Each asks for administrator
authorization through the desktop's polkit prompt.

## Loading a model

In Models, select a model, optionally enter a keep alive (`10m`, `2h`, `-1` to keep it loaded) and a
context length, then Load. Cancel load abandons a slow load. Unload frees its memory; the Loaded models view
does the same for anything currently in memory.

## Downloading a model

Enter a name such as `llama3.2:3b` under Download a model and press Pull. Cancel stops the download,
and pulling the same name again resumes it.

## Changing service settings

In Service settings, fill in only what you want to change; the text under each field shows what
applies while it is blank, and a blue bar marks the fields you have filled in. Apply shows the exact file it will write before asking for authorization.

Apply is disabled while the settings would not work, and the Problems panel above it says why and what to
change. For example, a `q8_0` or `q4_0` K/V cache cannot be combined with flash attention `0`. If
only your other unit files have such a problem, it appears as a warning, which you can usually fix by
filling in that setting here, and Apply stays available.
Clearing every field and applying removes the app's file, returning the service to its previous
settings.

If the service does not come back after an apply, check Logs, then fix or clear the value and
apply again. The previous version of the app's file is kept beside it with a `.bak` suffix.

## Managing another service name or address

In Preferences, set the systemd service name if it is not `ollama`, or an API address to use instead
of the one derived from the service's `OLLAMA_HOST`. They are saved to
`~/.config/ollama-control-panel/preferences.json`.
