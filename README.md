<!-- Modified by GCPD, 2026: added fork notice, marked NVIDIA support and release links as referring to the original project, updated log path; Revit 2021 limitation; installation of build variants; export folder layout; download section and warning about installing next to the NVIDIA plugin -->
# Revit to USD (fork of NVIDIA usd-exporter-revit)

**Revit to USD** is a fork of [NVIDIA usd-exporter-revit](https://github.com/NVIDIA-Omniverse/usd-exporter-revit), maintained by GCPD at [github.com/GCPDdetYakub/revit-to-usd](https://github.com/GCPDdetYakub/revit-to-usd). It is not an NVIDIA product and is not supported by NVIDIA.

## Download

Download the archive for your Revit version from [Releases](https://github.com/GCPDdetYakub/revit-to-usd/releases). Archive names are `RevitToUsd_<version>_<variant>.zip`:

| Revit | Archive variant |
| --- | --- |
| 2021 | `Revit2021_net48` |
| 2022 | `Revit2022_net48` |
| 2023 | `Revit2023_net48` |
| 2024 | `Revit2024_net48` |
| 2025.0 - 2025.4 | `Revit2025.0-2025.4_net8` |
| 2025.5 and later | `Revit2025.5-plus_net10` |
| 2026.0 - 2026.4 | `Revit2026.0-2026.4_net8` |
| 2026.5 and later | `Revit2026.5-plus_net10` |
| 2027 | `Revit2027_net10` |

To install:

1. Close Revit.
2. Unblock the downloaded archive before unpacking: right-click the `.zip` → **Properties** → check **Unblock** → **OK**, or in PowerShell: `Unblock-File .\RevitToUsd_*.zip`. Otherwise Windows marks the files as downloaded from the internet and Revit (especially 2021–2024) may refuse to load the add-in.
3. Unpack the archive into `%AppData%\Autodesk\Revit\Addins\<year>\` so that `RevitToUsd.addin` and the `RevitToUsd` folder are directly inside it. Do not install into Program Files.

Install **only one** archive per Revit year. For Revit 2025 and 2026, choose by the installed Revit update; after updating Revit from 2025.4 to 2025.5 (or 2026.4 to 2026.5), replace the net8 variant with the net10 one.

**Do not install Revit to USD together with the original NVIDIA usd-exporter-revit in the same Revit version.** Both load native libraries with the same names (`usd_exporter_revit.dll`, OpenUSD, Python), so only one of them can work correctly in one Revit session. Remove the NVIDIA plugin for that Revit version first.

The version is shown in the plugin's **About** dialog.

Differences from the original:

- Fixed handling of non-ASCII (e.g. Cyrillic) names and paths without switching the Revit process locale to UTF-8, which crashed Revit on Russian Windows when creating projects from templates with Cyrillic lookup tables.
- Renamed user-facing parts so the fork does not overwrite the original's add-in file, settings or logs: ribbon tab "Revit to USD", own add-in ID, settings and output under `Documents\RevitToUsd`, logs under `%USERPROFILE%\.revit_to_usd`.
- Builds are not signed by NVIDIA, so the Authenticode check of the original is disabled.
- Every export is written to its own folder: `<output folder>/<name>/<name>.usdc` with `Looks.usdc`, `Looks`, `Families`, `Links`, `Drawings` and `IES` next to it. Exports no longer overwrite each other's materials and families. Move or copy the **whole folder**: the files refer to each other with relative paths. If the output folder already has the name of the export, it is used as is. A `.usdz` export is still a single file.

Known limitations:

- Revit 2021: rooms and spaces are exported without color fill scheme coloring, and the settings dialog shows no color fill schemes. The Revit 2021 API does not expose `ColorFillScheme`.

## Building from source

Build all variants with `tools\gcpd\build-all.ps1` (requires Visual Studio 2022 Build Tools with C++ v143 and CMake, .NET SDK 10, Revit API references in `C:\Tools\_refs\Revit API\<build>` or `-RevitApiRoot`). The release version is set with `-Version` (default in the script) and shown in the About dialog. Results go to `_build\gcpd-plugins\<variant>\`.

| Variant folder | Revit | .NET |
| --- | --- | --- |
| `Revit2021_net48` | 2021 | .NET Framework 4.8 |
| `Revit2022_net48` | 2022 | .NET Framework 4.8 |
| `Revit2023_net48` | 2023 | .NET Framework 4.8 |
| `Revit2024_net48` | 2024 | .NET Framework 4.8 |
| `Revit2025.0-2025.4_net8` | 2025.0 - 2025.4 | .NET 8 |
| `Revit2025.5+_net10` | 2025.5 and later | .NET 10 |
| `Revit2026.0-2026.4_net8` | 2026.0 - 2026.4 | .NET 8 |
| `Revit2026.5+_net10` | 2026.5 and later | .NET 10 |
| `Revit2027_net10` | 2027 | .NET 10 |

To install, close Revit and copy the contents of one variant folder (`RevitToUsd.addin` and the `RevitToUsd` folder) into `%AppData%\Autodesk\Revit\Addins\<year>\`.

Install only one variant per Revit year: all variants of a year go to the same `Addins\<year>` folder. For Revit 2025 and 2026, choose by the installed Revit update: 2025.0 - 2025.4 -> `Revit2025.0-2025.4_net8`, 2025.5 and later -> `Revit2025.5+_net10`; the same for 2026. After updating Revit from 2025.4 to 2025.5 (or 2026.4 to 2026.5), replace the net8 variant with the net10 one.

Internal names (namespaces, assemblies, DLLs, native functions) are kept as in the original to simplify merging upstream updates.

License: Apache-2.0, see [LICENSE.md](LICENSE.md) and [Third_Party_Notices.md](Third_Party_Notices.md). Original work copyright NVIDIA CORPORATION & AFFILIATES; modifications copyright 2026 GCPD.

The rest of this document is the original NVIDIA README. Statements about NVIDIA maintenance, releases and support refer to the original project.

# usd-exporter-revit

Export Autodesk Revit models to OpenUSD for use in NVIDIA Omniverse and other applications in the OpenUSD ecosystem.

**Notice:** This project downloads and installs additional third-party open-source software. Review license terms for those projects before use.

# Overview

usd-exporter-revit adds OpenUSD export workflows to Autodesk Revit on Windows. It supports single-view and batch exports, preserves Revit geometry and BIM data, and exposes an export API for custom Revit-to-OpenUSD workflows.

Exports write to local folders selected through the standard Windows file picker.
Treat exported USD, textures, and plugin logs as sensitive: they can contain proprietary
geometry, element names, and optional BIM parameters.

## Components

### UsdExporterRevit

- [App](source/UsdExporterRevit/App.cs): Application-level Revit API integration and event handling.
- [Dialogs](source/UsdExporterRevit.UI/Dialogs.cs): WPF settings and About dialogs.
- [Commands](source/UsdExporterRevit/Commands/ExportCommands.cs): Commands connected to Revit ribbon actions.
- [External events](source/UsdExporterRevit/EventHandler.cs): Out-of-process Revit interaction used primarily by test automation.
- [Storage](source/UsdExporterRevit/ExtensibleStorage.cs): Export settings persisted to external files or Revit Extensible Storage.

### UsdExporterRevitCore

- [Exporter](source/UsdExporterRevitCore/Exporter.cs): Entry point for single-view and batch exports.
- [Settings](source/UsdExporterRevitCore/UsdExporterRevitSettings.cs): Export and batch-export configuration.
- [Export context](source/UsdExporterRevitCore/ExportContext.cs): Revit `ExportContext` implementation that captures geometry and materials.
- [USD](source/UsdExporterRevitCore/Usd/): OpenUSD representation and authoring classes.
- [Revit](source/UsdExporterRevitCore/Revit/): Revit concepts and their OpenUSD mappings.
- [Managers](source/UsdExporterRevitCore/Managers/): Export and material management.

`UsdExporterRevitCore` contains the reusable export API and OpenUSD authoring logic. Its [native bindings](source/bindings/) connect the Revit API in C# to [OpenUSD](https://openusd.org/release/index.html) in C++.

### UsdExporterRevitSetup

Installer and uninstaller for `UsdExporterRevit.addin` across supported Revit versions.

### RevitTestHarness

Command-line test application that automates Revit over IPC to open models, apply export settings, run exports, and close models.

# Getting Started

1. Install a licensed copy of Revit 2024, 2025, or 2026.
2. Install build requirements listed below.
3. Clone this repository.
4. Build plugin for installed Revit version:

```powershell
.\repo.bat --set-token revit_ver:2024 build --config release
```

Replace `2024` with `2025` or `2026` as needed.

5. Run `UsdExporterRevitSetup<Revit_Version>.exe` from release build output and accept UAC prompt.
6. Open a model in Revit and use USD Exporter ribbon to export it.

# Requirements

- OS/architecture: Windows 10 or 11, x64.
- Host application: Licensed Autodesk Revit 2024, 2025, or 2026 installation.
- IDE/build tools: Visual Studio 2022 with **Desktop development with C++** and **.NET desktop development** workloads.
- Build system: [CMake](https://cmake.org/download/) 3.20 or newer on `PATH`.
- Native toolchain: MSVC v143 and Windows 11 SDK.
- Managed toolchain: .NET Framework 4.8 SDK and targeting pack.
- Revit 2025/2026: [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0).
- Revit 2024: Autodesk Revit 2024 SDK (RevitDevKit), obtained separately from Autodesk.

For Revit 2024, uncomment `revitdevkit_2024` in `deps/target-deps.packman.xml` and set its source to your local SDK:

```xml
<dependency name="revitdevkit_2024" linkPath="../_build/target-deps/revitdevkit_2024">
    <source path="C:/path/to/your/RevitDevKit_2024" />
</dependency>
```

Do not commit machine-specific SDK paths. Revit 2025 and 2026 builds do not require this override.

# Usage

1. Open a Revit model.
2. Select export command from USD Exporter ribbon.
3. Choose export settings and a private local output folder (avoid network shares, Public folders, and cloud-synced locations when handling proprietary models).
4. Export model as OpenUSD.

Per-model settings are stored in `%USERPROFILE%\Documents\Omniverse\UsdExporterRevit\<model name>\settings.json`, or inside Revit file when 1-Click Export is enabled.

Supported output formats are `.usd`, `.usda`, `.usdc`, and `.usdz`.

### USDZ support

USDZ export creates a package from temporary USDC layers. The `.usd`, `.usda`, and `.usdc` export paths remain unchanged.

USDZ preserves:

- Geometry, hierarchy, transforms, metadata, material bindings, cameras, lights, and enabled export options.
- Referenced USD layers, payload layers, image textures, and other resolved dependencies.
- `UsdPreviewSurface` material networks, including supported colors, texture maps, opacity, roughness, metallic values, and normal maps.

USDZ removes:

- MDL shader prims.
- `outputs:mdl:*` material connections.
- `.mdl` asset paths.

Standard USDZ tools do not support MDL. Revit-derived materials use their `UsdPreviewSurface` representation in the package.

User-mapped MDL-only materials do not retain their appearance unless they also provide a `UsdPreviewSurface` representation.

All non-MDL dependencies must resolve during packaging. A failure reports an error and does not replace an existing package.

USDZ packages are read-only packages. Export to `.usd`, `.usda`, or `.usdc` when the downstream workflow requires editable layers or MDL.

Plugin logs are stored in:

```text
%USERPROFILE%\.revit_to_usd\logs\Revit-<revit version>\UsdExporterRevit-<plugin version>\<YYYYMMDD_HHMMSS>.log
```

Logs may include full filesystem paths, document titles, and element names. Restrict access to this directory and share logs carefully.
- User documentation: [Revit documentation](https://docs.omniverse.nvidia.com/connect/latest/revit.html)
- OpenUSD documentation: [openusd.org](https://openusd.org/release/index.html)
- Core entry point: [Exporter.cs](source/UsdExporterRevitCore/Exporter.cs)

## Releases & Roadmap

- Release history: [CHANGELOG.md](CHANGELOG.md)
- Published downloads of the original NVIDIA plugin: [NVIDIA NGC Catalog](https://catalog.ngc.nvidia.com/orgs/nvidia/teams/omniverse/resources/omni_usd_exporter_revit)

# Contribution Guidelines

- Start here: [CONTRIBUTING.md](CONTRIBUTING.md)
- Keep changes focused and add tests for affected behavior.
- Sign off commits using Developer Certificate of Origin instructions in `CONTRIBUTING.md`.

Development quickstart:

```powershell
git clone <repository-url>
cd usd-exporter-revit
.\repo.bat --set-token revit_ver:2024 build --config release
.\repo.bat test --suite core --config release
```

Before running Revit integration tests, download `rac_basic_sample_project.rvt` for your Revit version and place it in `tests/inputs/<ver>/rac_basic/`. See [tests/LICENSE.md](tests/LICENSE.md) and [tests/inputs/README.md](tests/inputs/README.md).

```powershell
.\repo.bat test --suite revit2024 --config release
```

Run Revit integration tests from an elevated command prompt. Replace `2024` with installed Revit version.

## Debugging (Visual Studio 2022)

Close Revit before rebuilding so plugin DLLs are not locked. Open `source/solutions/UsdExporterRevit<ver>.sln`, set `UsdExporterRevit<ver>` as the startup project, then configure an **Executable** launch profile:

1. Project properties → **Debug** → **General** → **Open debug launch profiles UI**.
2. Add a profile with **Executable** set to the matching Revit install, for example `C:\Program Files\Autodesk\Revit 2024\Revit.exe`. Enable **Native code debugging** (needed to step into native `usd_exporter_revit` / OpenUSD bindings).
3. Select that profile in the debug target dropdown and press **F5**.

## Governance & Maintainers

The original project is maintained by NVIDIA. This fork is maintained by GCPD and is not supported by NVIDIA. Repository owners review contributions and manage releases, issue triage, and project direction.

## Security

- Vulnerability disclosure: [SECURITY.md](SECURITY.md)
- Do not report security vulnerabilities through public issues.

## Support

- Original project support level: Maintained (NVIDIA). For this fork, use the [Revit to USD issue tracker](https://github.com/GCPDdetYakub/revit-to-usd/issues).
- Original product documentation: [Revit documentation](https://docs.omniverse.nvidia.com/connect/latest/revit.html)
- Report reproducible defects and feature requests through repository issue tracker.
- Include plugin version, Revit version, reproduction steps, and relevant logs.

# Community

For the original project, join NVIDIA Omniverse developer community through [NVIDIA Developer Forums](https://forums.developer.nvidia.com/c/omniverse/300).

# References

- [Autodesk Revit](https://www.autodesk.com/products/revit/overview)
- [OpenUSD](https://openusd.org/)
- [NVIDIA Omniverse](https://www.nvidia.com/en-us/omniverse/)
- [usd-exporter-revit documentation](https://docs.omniverse.nvidia.com/connect/latest/revit.html)

# License

This project is licensed under the Apache License, Version 2.0 and the Creative
Commons Attribution 4.0 International Public License. See `LICENSE.md` for details.

Third-party notices and license attributions are listed in
`Third_Party_Notices.md`.
