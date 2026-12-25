<!-- Modified by GCPD, 2026: Revit to USD (GCPD fork) releases added above the NVIDIA history. -->
# Revit to USD 1.2.0 (GCPD fork)
- Fixed: normals of rotated parts (curtain wall mullions and similar) stayed in the frame of the part while its points were turned, so these parts were lit wrong. The error was in the original NVIDIA code as well
- Added `Exporter.ElementOrigin` for other add-ins that share the core: the origin of an element; its points are then written relative to it before they are rounded to float. Without it the export is the same as in 1.1.0

# Revit to USD 1.1.0 (GCPD fork)
- Fixed: with the plugin installed, accelerated graphics did not turn on in Revit 2026 and 2027. The plugin now uses its own build of OpenUSD 26.08 with names of its own (`rtusd_*.dll`), so it works side by side with the OpenUSD of Revit
- Fixed: now and then names and values of properties got extra characters (strings were passed to the native core without a terminating NUL)
- MaterialX 1.39.5 linked statically into `rtusd_usdMtlx.dll`, with its standard library; `.mtlx` files open through the bundled OpenUSD

# Revit to USD 1.0.0 (GCPD fork)
- First release of the fork; see README, section 5

# 2.0
- Updated to OpenUSD 26.08
- Updated bundled Python runtime to 3.12.16
- Replaced the legacy Asset Validator with usd-validation-nvidia 1.21.0
- Removed fmt dependency
- Added USDZ export. Unsupported MDL shader prims, MDL output connections, and `.mdl` asset paths are removed from USDZ packages
- Improved USD export performance for large Revit models with thousands of materials
- Renamed UsdExporterRevitSDK to UsdExporterRevitCore
- Extended Room and MEP Space export with stable identifiers, normalized metadata, boundaries, and available relationship data

# 1.0

- Initial release of usd-exporter-revit