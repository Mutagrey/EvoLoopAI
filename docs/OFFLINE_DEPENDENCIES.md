# Offline Dependencies

The runtime must not download dependencies during normal execution, tests, or startup.

Vendored assets live under `vendor/`:

- `vendor/tools/<rid>/` contains optional helper binaries such as `rg.exe` and `fd.exe`.
- `vendor/web/` contains static browser libraries for the later localhost UI.
- `vendor/nuget/` contains NuGet packages required by build-time TUI dependencies.
- `vendor/manifest.json` records version, source artifact, license, relative path, and SHA256.
- `vendor/THIRD_PARTY_NOTICES.md` records license notices.

Tool resolution order:

1. Explicit configured path from `AgentConfiguration.ToolPaths`.
2. Bundled tool for the current runtime id.
3. Tool found on `PATH`.
4. Built-in .NET fallback when supported.

Current bundled native tools target `win-x64`, which is the first corporate Windows deployment target. Other platforms continue to work through configured tools, `PATH`, or .NET fallbacks until their bundles are added.

NuGet restore uses only the local `vendor/nuget` source by default. Runtime execution does not download NuGet packages. The current vendored package set is:

- `Terminal.Gui` 1.19.0 for the primary TUI.
- `NStack.Core` 1.1.1, `System.Management` 9.0.4, `System.CodeDom` 9.0.4, and `System.ValueTuple` 4.5.0 as transitive package dependencies.
