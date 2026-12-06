<!-- Modified by GCPD, 2026: build, components and debugging, retold from the original NVIDIA README (CC-BY-4.0), changed. -->
# Building Revit to USD

## Requirements

- Windows 10 or 11, x64.
- Visual Studio 2022 Build Tools: C++ (MSVC v143, Windows 11 SDK) and .NET desktop development; CMake 3.20 or newer
  on `PATH`.
- .NET Framework 4.8 targeting pack, .NET SDK 10 (builds the net8 and net10 variants).
- Revit API references for every variant in `C:\Tools\_refs\Revit API\<build>` (or `-RevitApiRoot`). They are
  Autodesk files and are not part of the repository.

## Build

```powershell
pwsh tools\gcpd\build-all.ps1 -Version 1.0.0
pwsh tools\gcpd\build-all.ps1 -Version 1.0.0 -Variants 'Revit2026.5+_net10'
```

`-Version` is written into the assemblies and shown in the About window. The results go to
`_build\gcpd-plugins\<variant>\`, the build logs to `_build\gcpd-logs\`.

| Variant folder | Revit | .NET |
| --- | --- | --- |
| `Revit2021_net48` … `Revit2024_net48` | 2021 – 2024 | .NET Framework 4.8 |
| `Revit2025.0-2025.4_net8` | 2025.0 – 2025.4 | .NET 8 |
| `Revit2025.5+_net10` | 2025.5 and later | .NET 10 |
| `Revit2026.0-2026.4_net8` | 2026.0 – 2026.4 | .NET 8 |
| `Revit2026.5+_net10` | 2026.5 and later | .NET 10 |
| `Revit2027_net10` | 2027 | .NET 10 |

To install a build, close Revit and copy the contents of one variant folder (`RevitToUsd.addin` and the `RevitToUsd`
folder) into `%AppData%\Autodesk\Revit\Addins\<year>\`. One variant per Revit year.

The original build with `repo.bat` (`.\repo.bat --set-token revit_ver:2024 build --config release`) and its test
suites (`.\repo.bat test --suite core`) are kept unchanged; see the original README.

## What is inside

- `source/UsdExporterRevit` — the Revit add-in: ribbon, commands, settings storage.
- `source/UsdExporterRevit.UI` — settings, progress and About windows (WPF).
- `source/UsdExporterRevitCore` — the export: reads the Revit view (`ExportContext`), materials, links, BIM data,
  and writes USD through native bindings.
- `source/cpp`, `source/bindings` — the native library on OpenUSD and its C# bindings.
- `tools/gcpd` — fork build script and [verification scripts](tools/gcpd/verify/README.md).

Internal names (namespaces, assemblies, DLLs, native functions) are kept as in the original, so that updates of the
original project can be merged.

## Debugging (Visual Studio 2022)

Close Revit before rebuilding, so the DLLs are not locked. Open `source/solutions/UsdExporterRevit<ver>.sln`, make
`UsdExporterRevit<ver>` the startup project and add a debug launch profile of type **Executable** with the matching
`Revit.exe`; enable **Native code debugging** to step into the native library.

Logs: `%USERPROFILE%\.revit_to_usd\logs\Revit-<version>\UsdExporterRevit-<version>\<date_time>.log`.

## Contributing

Issues and pull requests: [github.com/GCPDdetYakub/revit-to-usd](https://github.com/GCPDdetYakub/revit-to-usd).
Keep changes small, one fix per commit, and mark changed NVIDIA files with `Modified by GCPD, <year>: …`.
[CONTRIBUTING.md](CONTRIBUTING.md) and [SECURITY.md](SECURITY.md) are the original NVIDIA files.

---

Based on the README of [NVIDIA usd-exporter-revit](https://github.com/NVIDIA-Omniverse/usd-exporter-revit#readme)
(CC-BY-4.0, © NVIDIA CORPORATION & AFFILIATES), changed by GCPD.
