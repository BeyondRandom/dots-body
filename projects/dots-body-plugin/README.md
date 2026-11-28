# Dots Body skill and local helper

The Dots Body Windows installer can register this local marketplace in Codex.
The skill explains how to discover recipes, chain actions, and check evidence.
The helper supports schema discovery and local calls in a connected Windows
owner session. It uses the same permissions as the app.

From an installed copy, run `DotsBody.Helper.exe doctor` or
`DotsBody.Helper.exe tools`. The helper is in
`plugin/plugins/dots-body/skills/dots-body/bin` under the app directory.
See the skill beside it for its JSON input and image output.

Build from the repository root with `./scripts/build-release.ps1`. You can
also build this package after building Dots Body with `./build.ps1` inside
this directory.
