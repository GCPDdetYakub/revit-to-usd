<!-- Modified by GCPD, 2026: README rewritten for architects; the build and development parts of the original NVIDIA README are retold in BUILDING.md. Documentation based on NVIDIA usd-exporter-revit (CC-BY-4.0), changed. -->
**English** | [Русский](README.ru.md)

# Revit to USD

## 1. About the original project

Revit to USD is a fork of [NVIDIA usd-exporter-revit](https://github.com/NVIDIA-Omniverse/usd-exporter-revit).
It is **not an NVIDIA product and is not supported by NVIDIA**. Many thanks to NVIDIA for the original plugin: it is
a good base, and this fork only builds on it.

- Code: Apache License 2.0. Documentation: Creative Commons Attribution 4.0 (CC-BY-4.0).
  Original work © NVIDIA CORPORATION & AFFILIATES; changes © 2026 GCPD. See [LICENSE.md](LICENSE.md) and
  [Third_Party_Notices.md](Third_Party_Notices.md).

## 2. Glossary

| Word | Meaning |
| --- | --- |
| USD (OpenUSD) | An open file format for 3D scenes. Omniverse, Blender, Houdini, Unreal and others read it. |
| Omniverse | NVIDIA's platform for real-time visualisation and simulation built on USD. |
| PBR material | A material described by physical properties (color, roughness, metal, relief) so it looks alike in any renderer. |
| Instances | One shape stored once and placed many times (e.g. 200 identical windows). The file stays small. |
| Link | A Revit model loaded into another one (Insert → Link Revit). |
| Shared coordinates | The common coordinate system of a project and its links, tied to the site. |

## 3. What it is

A Revit add-in that exports a 3D view to USD: geometry, materials with textures, lights, cameras, links and,
if you want, BIM parameters. The result opens in Omniverse, Blender, usdview and other USD programs.

<!-- TODO: picture — the same model in Revit, Omniverse and Blender side by side (from the owner) -->

## 4. Why a fork

So that the USD file looks the same as the model in Revit — in any language of Revit, with links, materials and
building services. The fork only fixes the transfer; it adds no new tools of its own.

## 5. What has changed

The original plugin was made mainly for English Revit and a single model. The fork completes it:

| What | In the original version | In Revit to USD |
| --- | --- | --- |
| Language of Revit | Non-English names of categories and parameters were not recognised; Revit could crash on Russian Windows | Works in any language, names and paths in any alphabet |
| Links | Position, units and copies of a link were not always taken into account | Links are in place, every copy and nested link included |
| Shared coordinates | Links and lights stayed at the internal origin | The whole model, links and lights included, is in the chosen coordinate system |
| Textures | Size, rotation and offset were read only by Omniverse | The same size, rotation and offset in any USD program |
| Color and tint | Tint, image fade and elements without a material were not taken into account | Colors as Revit shows them |
| Glass, water, mirror | Water was opaque, glass and water lost their maps, mirrors were transparent | Glass and water with relief, mirrors reflect |
| Identical families | Mirrored windows and fittings of different shapes could share one shape | Every instance keeps its own shape and mirroring |
| Pipes | Diameter, system material and short pieces were sometimes lost | Outside diameter, the material of the system, short pieces, sloped pipes |
| BIM parameters | Quotes, numbers and equal names could be written wrong; now and then a name or value got extra characters | Written in full and exactly |
| Rotated parts | Normals stayed in the frame of the part while its points were turned: curtain wall mullions and similar parts were lit wrong | Normals turn with the points |
| Revit 2026 and 2027 graphics | With the plugin installed, accelerated graphics did not turn on: Revit has its own OpenUSD with the same file names | The plugin has its own OpenUSD under names of its own; both work side by side |
| Export folders | Exports overwrote each other's materials | Every export is a folder of its own |

## 6. Installation

Download the archive for your Revit from [Releases](https://github.com/GCPDdetYakub/revit-to-usd/releases):

| Revit | Archive | Checked in Revit |
| --- | --- | --- |
| 2021 | `RevitToUsd_<version>_Revit2021_net48.zip` | 1.0.0; 1.1.0 (as rc.2); 1.2.0 (as rc.1: element origin) |
| 2022 | `RevitToUsd_<version>_Revit2022_net48.zip` | 1.0.0; 1.1.0 built only; 1.2.0 built only |
| 2023 | `RevitToUsd_<version>_Revit2023_net48.zip` | 1.0.0; 1.1.0 built only; 1.2.0 built only |
| 2024 | `RevitToUsd_<version>_Revit2024_net48.zip` | 1.0.0; 1.1.0 built only; 1.2.0 built only |
| 2025.0 – 2025.4 | `RevitToUsd_<version>_Revit2025.0-2025.4_net8.zip` | built only |
| 2025.5 and later | `RevitToUsd_<version>_Revit2025.5-plus_net10.zip` | 1.0.0; 1.1.0 built only; 1.2.0 built only |
| 2026.0 – 2026.4 | `RevitToUsd_<version>_Revit2026.0-2026.4_net8.zip` | built only |
| 2026.5 and later | `RevitToUsd_<version>_Revit2026.5-plus_net10.zip` | 1.0.0; 1.1.0 (as rc.1, in 2026.5); 1.2.0 (as rc.1, in 2026.5: normals) |
| 2027 | `RevitToUsd_<version>_Revit2027_net10.zip` | 1.0.0; 1.1.0 (as own-usd.2, in 2027.4); 1.2.0 (as rc.1: element origin) |

Revit 2025 and 2026 changed their .NET version with update 5, so they need different archives. The update is shown
in Revit → About. After updating Revit from x.4 to x.5, replace the archive. "Built only" means it was not checked in
that Revit: for 2025.0–2025.4 and 2026.0–2026.4 there was no such Revit, the other 1.1.0 archives were not checked
again because their OpenUSD is the same as in the checked ones; the 1.2.0 changes are in C# code common to all
versions and were checked in Revit 2021, 2026.5 and 2027.

1. Close Revit.
2. **Unblock the archive** before unpacking: right-click the `.zip` → Properties → tick **Unblock** → OK.
   Otherwise Windows marks the files as downloaded from the internet and Revit may not load the add-in.
3. Unpack it into `%AppData%\Autodesk\Revit\Addins\<year>\`, so that `RevitToUsd.addin` and the `RevitToUsd`
   folder lie directly in it. One archive per Revit year.
4. Start Revit: a **Revit to USD** tab appears. The version is shown in its About window.

**Do not install it together with the original NVIDIA plugin in the same Revit version** — they use libraries with the
same names and only one of them works. Remove the NVIDIA plugin first.

Requirements: Windows 10 or 11 (64-bit), a licensed Revit 2021–2027.

## 7. How to export

1. Open a 3D view. Set **Detail Level: Fine** — Revit gives fittings, handles and small parts only at Fine.
2. Revit to USD tab → **USD Export**.
3. Choose the settings and the **Output Folder**, then export. <!-- TODO: screenshot of the settings window (from the owner) -->

Two typical sets:

| Setting | For visualisation | For coordination |
| --- | --- | --- |
| Instance Families | on | on |
| Include BIM Data | off | on |
| Coordinate System | Internal Origin | Shared Coordinates |
| Include Links | on | on |
| Include Lights (Exported without instancing) | on | off |

Use a local folder of your own for the export (not a network share or a cloud-synced folder): the files contain the
geometry, names and parameters of the model. **Batch** exports several views or models at once.

A `.usdz` file is a single packed file: it keeps the geometry and the simple (UsdPreviewSurface) materials, without
the Omniverse (MDL) materials.

## 8. What you get

```text
<Output Folder>\<name>\
  <name>.usdc     the model — open this file
  Looks.usdc      materials
  Looks\          textures
  Families\       shapes of families (with Instance Families)
  Links\          links
  IES\            light profiles
```

**Move or copy the whole folder** — the files refer to each other.

- **Omniverse** (USD Composer): File → Open → `<name>.usdc`. Omniverse materials (MDL) are used.
- **Blender** 4.x: File → Import → Universal Scene Description. Simple materials (UsdPreviewSurface) are used.
- **usdview**: `usdview <name>.usdc` — a quick look at the structure and the BIM data.

## 9. What is exported and what is not

| Exported | Simplified | Not exported |
| --- | --- | --- |
| Geometry of the 3D view, links | Procedural maps (tile, checker, noise…) — by their main color | What Revit does not draw in 3D (annotations, lines, empty families) |
| Materials, textures, relief, transparency | One relief map per material | View filters and graphic overrides |
| Lights with IES profiles, cameras | Paint and metal finishes (procedural) | Color schemes of rooms in Revit 2021 |
| Rooms, spaces, BIM parameters | Pipe insulation — as a mesh | |

## 10. If something is wrong

| Problem | What to do |
| --- | --- |
| No fittings, handles or small parts | Set Detail Level of the view to **Fine** and export again |
| Dots or noise on surfaces in Omniverse | Switch off DLSS or change its mode in the render settings |
| Lights are huge in Blender | Blender reads the size of USD lights its own way; scale them down in Blender |
| The add-in does not appear in Revit | Unblock the archive (step 2 of Installation), check the folder and the Revit year |
| Revit 2021 and 2022+ give a part another material | A "By Category" material of nested families comes from Revit itself; the plugin writes what Revit gives |

The log of every export is in `%USERPROFILE%\.revit_to_usd\logs\`. It contains paths and names of the model —
share it carefully.

## 11. How it was checked

- Test models: a material reference (all Revit material types), a house with families and mirrored windows,
  a federated model with links, building services and lights.
- Compared by eye in Revit, Omniverse and Blender; positions of families compared with Revit.
- The standard OpenUSD checks (`usdchecker`), our scripts for paths, texture size and mirroring
  ([tools/gcpd/verify](tools/gcpd/verify/README.md)).
- 1.0.0 was checked in Revit 2021, 2022, 2023, 2024, 2025.5, 2026.5 and 2027.4; the 2025.0–2025.4 and 2026.0–2026.4
  archives are built only.
- 1.1.0 was checked in Revit as release candidates with the same OpenUSD: rc.2 in Revit 2021, rc.1 in Revit 2026.5,
  own-usd.2 in Revit 2027.4. The other 1.1.0 archives are built only. Outside Revit the native core of each of the nine
  1.1.0 archives was checked: a test scene (byte for byte the same as with rc.2 for Revit 2027, apart from the
  creator line), strings of 1–64 bytes through the bindings built from the source (`cstring_test`, .NET 8 and
  .NET Framework 4.8), and loading together with the OpenUSD of Revit 2026 and of Revit 2027 in both orders. The C#
  assemblies of the archives were not checked outside Revit.
- 1.2.0 was checked in Revit as rc.1: normals in Revit 2026.5 (the test model with curtain walls, every triangle
  checked; apart from normals of rotated parts and the creator line the export is the same as with 1.1.0), and
  `Exporter.ElementOrigin` in Revit 2021 and 2027 through another add-in that uses it (elements, links and
  nested links included, positions the same within 0.0015 mm). Round pipes are written as before, without the origin;
  this fix came after rc.1 and works only with `Exporter.ElementOrigin` set, it was not checked in Revit. The other
  archives are built only; the changes are in C# code common to all versions. Outside Revit the native core of each
  of the nine 1.2.0 archives was checked as for 1.1.0.

## 12. For developers

How to build, what is inside and how to debug: [BUILDING.md](BUILDING.md).

Another add-in that shares the core can give the origin of each element (`Exporter.ElementOrigin`, see its comment
in `source/UsdExporterRevitCore/Exporter.cs`): walls, floors, roofs and curtain walls are then written relative to it
before rounding. Round pipes are written as before. The plugin itself does not use it.

---

Original README of NVIDIA usd-exporter-revit:
[github.com/NVIDIA-Omniverse/usd-exporter-revit](https://github.com/NVIDIA-Omniverse/usd-exporter-revit#readme).
This document is based on it (CC-BY-4.0, © NVIDIA CORPORATION & AFFILIATES) and has been changed by GCPD.
