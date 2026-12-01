# Ollama API

`OllamaClient` is the only code that talks to the server over HTTP, and `ServerAddress` decides where.
This document covers the places where Ollama's API does not do what its names suggest.

## Quick and long requests

Listing, showing, copying, deleting and unloading must answer within 15 seconds, so a server that
accepts connections but never replies is reported rather than waited for. Loading and downloading have
no limit: a large model takes minutes to load and a download takes as long as the network does. The
user cancels those instead, and cancelling the request makes the server abandon the work.

## Loading and unloading

There is no load or unload endpoint. Loading is a generate request with no prompt, which loads the
model and produces nothing; unloading is the same request with a keep alive of zero. Embedding-only
models refuse generate requests, so they are loaded with an embed request of empty input instead, which
the client chooses from the model's reported capabilities.

Keep alive is read differently by type: a JSON number is seconds, negative meaning forever, while a
string must carry a unit such as `10m` and a bare `300` is rejected. Text typed as a whole number is
therefore sent as a number and anything else as a string.

## Downloads

A download streams one JSON object per line, with progress for the layer being fetched. An error line,
or a stream that ends without a final `success`, is a failure, since a dropped connection otherwise
looks like a short download.

## Errors

When the server refuses a request it explains in an `error` field, and that text is what the user sees.
Without one the status code and body are shown. Request bodies are sent with a length rather than
chunked, which proxies in front of Ollama sometimes require.

## Finding the server

The address is the user's own choice if there is one, else the `OLLAMA_HOST` of the service, else that
of this process, else `127.0.0.1:11434`. It is read the way Ollama reads it: scheme and port are
optional, the default port depends on the scheme, and an address meaning "all interfaces" is replaced
by the loopback address because a client cannot connect to it.
