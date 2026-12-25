# Verification scripts (Revit to USD)

Compare positions of exported family instances in a USD file with their positions in Revit.
Revit positions come from the plugin log of a diagnostic build (`[RTU_MIRROR]` lines, branch
`diag/mirror`, enabled with `RTU_DEBUG_MIRROR=1`). The USD file to check can come from any build,
as long as it was exported from the same Revit model and view.

Requirements: Houdini (`hython`, has OpenUSD), or any Python with `pxr`.
Export settings: **Coordinate System = Internal Origin** (the log holds internal coordinates).

## Steps

1. Install the diagnostic build, set `RTU_DEBUG_MIRROR=1` for the user and restart Revit:
   ```powershell
   [Environment]::SetEnvironmentVariable('RTU_DEBUG_MIRROR','1','User')
   ```
2. Export the view once (this writes Revit bounding boxes to the log).
3. Install the build to check and export the same view (with and without Instance Families).
4. Run the checks (`--export N` selects the export run in the log that holds the Revit boxes;
   1 = first, -1 = last; the script prints the run it used):
   ```powershell
   $hython = 'C:\Program Files\Side Effects Software\Houdini 22.0.508\bin\hython.exe'
   $log = "$env:USERPROFILE\.revit_to_usd\logs\Revit-2026\UsdExporterRevit-2.0\<date_time>.log"
   & $hython tools\gcpd\verify\check_bbox.py $log 'C:\path\model.usdc' --export -1
   & $hython tools\gcpd\verify\check_windows.py $log 'C:\path\model.usdc' --export -1
   ```

## Scripts

- `check_bbox.py` — any family (windows, doors, furniture, face-based families). For every element in
  the log: a top-level instance must lie inside its Revit box (Revit boxes of hosted families also cover
  the opening, so they are larger); a shared nested instance must match its Revit box. Options:
  `--tol FEET` (default 0.03), `--all` (print OK elements too). Limitation: a reflection that keeps the
  element inside its box (symmetric family mirrored in place) is not detected; use a family-specific
  check for that.
- `check_mirror.py` — any family: flips and mirroring. All meshes of every instance are transformed into
  the instance's own frame (InstanceNode transform from the log), then instances of one family type are
  compared with each other: non-mirrored instances (`Mirrored=False`, any rotation, wall direction or
  flip arrows) must be identical, mirrored instances (`Mirrored=True`, Modify → Mirror) must be identical
  too, and the two groups must differ (reported as a reflection across a local axis: X = hand, Y = facing,
  Z = up, or across a plane offset from the insertion point). Detects instances moved through their
  insertion point, reflected in place, or with the reflection lost or added — which `check_bbox.py`
  can miss. The group reference is the instance that matches most others; the rest are listed.
  Options: `--family TEXT` (types whose name contains TEXT; default all), `--include-nested` (also shared
  nested families), `--tol FEET` (default 0.02), `--min N` (minimum instances per type, default 2).
  A warning "mirrored and non-mirrored instances are identical" is expected for symmetric families;
  for asymmetric ones it means the reflection was lost for the whole mirrored group (e.g. a shared
  instancing prototype). Place at least one non-mirrored and one mirrored instance of each type.
  ```powershell
  & $hython tools\gcpd\verify\check_mirror.py $log 'C:\path\model.usdc' --export -1 --include-nested
  ```
- `check_windows.py` — windows with a shared nested sill (`Подоконник`) and drip (`Отлив`), e.g.
  `B2B_Окно_2створки`: sill and drip positions, frame depth between them, and the handle side
  (mirrored windows must have it on the opposite side). Options: `--family NAME`,
  `--frame-mesh Mesh_<material id>`, `--handle-mesh Mesh_<material id>` (mesh names depend on the
  material ids of the family).
- `check_usd.py` — USD standard check with `usdchecker` (OpenUSD validators) from
  `_build\target-deps\usd\release\bin`. `usdchecker.exe` cannot open non-ASCII paths, so the file is copied with
  `Looks.usd[c]` and the `Looks`, `Families`, `Links`, `IES` and `Drawings` folders into `%TEMP%\rtu_check_<pid>` (removed afterwards, `--keep` leaves it).
  Messages about MDL (`MissingSourceTypeInRegistry` for sourceType `mdl`, unresolvable `OmniPBR.mdl` /
  `OmniGlass.mdl`) are listed as expected; everything else is an error. Runtime DLLs (tbb, python) are taken from
  the first `_build\gcpd-plugins\<variant>\RevitToUsd` (`--dlls DIR` to override). Any Python 3, no `pxr` needed.
  Note: the OpenUSD validators run from Houdini (`UsdValidation` in hython) report extra `MismatchedPropertyType`
  for `UsdUVTexture` inputs (`file`, `st`, `wrapS`, ...) because of Houdini's own shader registry; use `usdchecker`
  from the build dependencies.
  ```powershell
  & $hython tools\gcpd\verify\check_usd.py 'C:\path\model.usdc'
  ```
- `check_texture.py` — texture tile size (mm) on the geometry in the MDL network (`texture_scale`) and in the
  UsdPreviewSurface network (`UsdTransform2d` "StTransform"; without it one tile per st unit), plus translation
  and rotation in both. st units per metre are measured on the meshes bound to the material (Revit writes st in
  feet). Options: `--material TEXT`, `--expect MM_X,MM_Y` (Revit: Appearance → Image → Sample size), `--tol MM`.
  ```powershell
  & $hython tools\gcpd\verify\check_texture.py 'C:\path\model.usdc' --material Кирпич --expect 1300,1200
  ```
- `compare_exports.py` — compares exports of one model made by different Revit versions or builds (the first file is
  the reference): meshes, points, instances, lights, materials, world box and `creator`; meshes that differ in points,
  faces or material; materials found in one file only; reflected prims (negative determinant) and meshes with the same
  points whose world box or centroid moved by more than `--tol MM` (default 1). Replaces `check_mirror.py` when there
  is no log of a diagnostic build: a lost or extra reflection moves the centroid of an asymmetric part. Differences in
  points alone usually come from Revit's own triangulation. Options: `--details N` (default 20).
  ```powershell
  & $hython tools\gcpd\verify\compare_exports.py 'C:\path\2026\model.usdc' 'C:\path\2021\model.usdc'
  ```
- `check_coexist.py` — loads the OpenUSD of Revit 2026/2027 and the core in one process, in both orders, and writes
  a scene through the core. With the NVIDIA OpenUSD (`usd_` names) the second copy does not load (error 127); with
  OpenUSD built by `tools\gcpd\build-openusd.ps1` (`rtusd_`) both work. Run with the Python of the build.
  ```powershell
  $py = '_build\target-deps\python\python.exe'
  & $py -I tools\gcpd\verify\check_coexist.py '_build\gcpd-plugins\Revit2027_net10\RevitToUsd' 'C:\Program Files\Autodesk\Revit 2027\USD' core-first "$env:TEMP\coexist.usda"
  ```
- `check_paths.py` — every reference, payload and texture path in the folder of an export must be relative (`./...`),
  stay inside the folder and exist. `OmniPBR.mdl` and `OmniGlass.mdl` are skipped.
  ```powershell
  & $hython tools\gcpd\verify\check_paths.py 'C:\path\model'
  ```
- `rtu_log.py` — shared helpers (log parsing, USD bounding boxes).

Exit code: 0 — all checked elements are in place, 1 — problems found, 2 — usage error.

## cstring_test

Checks that strings reach the native core intact. Strings of 1–64 UTF-8 bytes (ASCII and Cyrillic) go through
the bindings many times under memory pressure, and once more from native memory where non-zero bytes follow
the encoded string. The saved stage must hold every name and value exactly. Builds for .NET 8 and .NET Framework 4.8.

```
dotnet build tools\gcpd\verify\cstring_test -c Release
tools\gcpd\verify\cstring_test\bin\Release\net8.0\cstring_test.exe <folder with usd_exporter_revit.dll> <out.usda> [rounds]
```

`-p:BindingsDir=<folder>` builds it against another copy of `source\bindings` (for example, the code before
the fix: there it fails).

## check_normals.py

Normals check: for every triangle the vertex normals must point the way of the triangle itself (cross product
of its edges in vertex order, with the mesh orientation). Finds normals left in the frame of a rotated part
while its points were moved (1.1.0 and earlier; for example curtain wall mullions).

```
hython tools\gcpd\verify\check_normals.py <file.usd[c]> [--angle 60] [--show 5]
```

Results by category, then the total; exit code 1 if wrong triangles are found.

## check_origin.py

Element origin check (`Exporter.ElementOrigin`): two exports of the same view, without and with the function.
Every point of every mesh must be in the same place in the scene; only the split between the points and the
Xform of the element may differ. Without the origin, points far from the origin are rounded to float in scene
coordinates (up to about 1 mm at 10 km), hence the default tolerance.

```
hython tools\gcpd\verify\check_origin.py <without.usd[c]> <with.usd[c]> [--tol-mm 1.0] [--show 10]
```
