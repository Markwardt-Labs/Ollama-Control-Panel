# API

The app has no public library API. This document covers how its internal pieces fit together.

## Shape

`App` is the composition root: it builds each service once and hands interfaces to the view models.
Services reach the outside world in three ways: the Ollama HTTP API (`IOllamaClient`), unprivileged
commands (`ICommandRunner`) and root commands (`IPrivilegedRunner`). `IServiceController` and
`IConfigurationStore` are built on the last two. There is one view model per window section, joined
by `MainViewModel`.

## Flow

1. `MainViewModel` loads the preferences, then reads the service configuration.
2. Reading the configuration raises an event, from which the server address is resolved: the address
   saved in the preferences, else the service's `OLLAMA_HOST`, else this process's `OLLAMA_HOST`, else
   `127.0.0.1:11434`.
3. Every few seconds it polls the service state and the server. Loaded models are re-read while the
   server answers, installed models when it becomes reachable, and the journal while it is on screen.
4. A failure nobody anticipated while updating is shown in the status bar and the next update runs
   as usual, rather than ending the app.
5. User actions call a service, report to the status bar and refresh what they changed. Service
   settings are only re-read after an apply, a preferences save or on request, so polling never
   overwrites unapplied edits.
