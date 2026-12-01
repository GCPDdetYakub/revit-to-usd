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
- `check_windows.py` — windows with a shared nested sill (`Подоконник`) and drip (`Отлив`), e.g.
  `B2B_Окно_2створки`: sill and drip positions, frame depth between them, and the handle side
  (mirrored windows must have it on the opposite side). Options: `--family NAME`,
  `--frame-mesh Mesh_<material id>`, `--handle-mesh Mesh_<material id>` (mesh names depend on the
  material ids of the family).
- `rtu_log.py` — shared helpers (log parsing, USD bounding boxes).

Exit code: 0 — all checked elements are in place, 1 — problems found, 2 — usage error.
