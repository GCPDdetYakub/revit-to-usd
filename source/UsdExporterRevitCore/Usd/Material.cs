// SPDX-FileCopyrightText: Copyright (c) 2023-2026 NVIDIA CORPORATION & AFFILIATES. All rights reserved.
// SPDX-License-Identifier: Apache-2.0
// Modified by GCPD, 2026: texture rotation (texture_WAngle) exported; UsdTransform2d for UsdPreviewSurface textures; unique texture folder per material; one description of the surface for all asset types (type by BaseSchema, name or properties; tint; linear colors; a transform for every map), report in the log; color of elements without a material; mirror is an opaque reflecting surface; index of refraction of glazing from its reflectance; normal maps from height maps; direction of the texture rotation; color list, roughness and relief of solid glass; color list of glazing; color list, transparency and gloss of water; offset of a rotated texture; water as glass; bump, roughness and color maps of glass in UsdPreviewSurface; image fade of the generic color; finish bumps of ceramic and stone, relief pattern of plastic, strength of the relief of stone and masonry, surface normal of layered materials; main color of tile and checker procedural maps
//
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Revit = Autodesk.Revit.DB;
using Autodesk.Revit.DB.Visual;
using System.IO;
using Autodesk.Revit.DB;

namespace UsdExporterRevitCore
{
internal class MaterialSource
{
    public Revit.Material Material;
    public Asset Asset;
    public MaterialSource(Revit.Material material, Asset asset)
    {
        Material = material;
        Asset = asset;
    }
}
internal class Material : Prim
{
    public MaterialAttributes Attributes;
    public string AssetPath;
    public string Module;

    public string TextureFolderAbsolute;
    public string TextureFolderRelative;

    // names are cut to 25 characters: without the id, materials with the same beginning share a folder
    public string TextureFolderName
    {
        get
        {
            string folderName = (string.IsNullOrEmpty(DisplayName) ? Name : DisplayName).RemoveBadWindowsFilePathChars();
            folderName = (folderName.Length > 25) ? folderName.Substring(0, 25) : folderName;
            return folderName.TrimEnd() + "_" + Id;
        }
    }

    public Dictionary<string, string> Textures = new Dictionary<string, string>();

    public bool InUse = false;

    // constructor for autodesk materials
    public Material(long stageId, Prim parent, MaterialSource source) : base(stageId, source.Material.Name, parent)
    {
#if DEBUG && MATERIALS
        usd.exporter.revit.log.info(source.Material.Name);
#endif
        PrimType = PrimType.Material;
        Kind = PrimKind.None;
        Id = source.Material.Id.GetValue();

        // these will be set during asset processing
        Attributes = new MaterialAttributes();
        AssetPath = string.Empty;
        Module = string.Empty;

        Stage stage = ExportManager.GetStage(stageId);

        TextureFolderAbsolute = stage.FolderPath.Replace("\\", "/");
        if (!TextureFolderAbsolute.EndsWith("/")) // NOSONAR
            TextureFolderAbsolute += "/";
        TextureFolderAbsolute += $"{ExportManager.Settings.Options.MaterialFolderName}/" + TextureFolderName + "/";
        TextureFolderRelative = $"./{ExportManager.Settings.Options.MaterialFolderName}/" + TextureFolderName + "/";

        processSource(source);
    }

    // constructor for mapped materials
    public Material(long stageId, Prim parent, string assetPath, string module, Revit.Material material) : base(stageId, material.Name, parent)
    {
        PrimType = PrimType.Material;
        Kind = PrimKind.None;
        Id = material.Id.GetValue();
        Attributes = new MaterialAttributes();
        AssetPath = assetPath;
        Module = module;
    }

    // constructor for generic color blob (rooms and spaces)
    public Material(long stageId, Prim parent, string name, Color color, long materialId) : base(stageId, name, parent)
    {
        PrimType = PrimType.Material;
        Kind = PrimKind.None;
        Id = materialId;
        Attributes = new MaterialAttributes();
        setOmniGlass();
        Attributes.GfVec3fs.Add(OmniGlass.GlassColor, usd.exporter.revit.core.sRgbToLinear(new usd.exporter.revit.GfVec3f(color.Red / 255f, color.Green / 255f, color.Blue / 255f)));
        Attributes.Floats.Add(OmniGlass.Ior, 1.0f);
        Attributes.Floats.Add(OmniGlass.OpacityAmount, 0.0f);
    }

    // constructor for elements without a material: the color Revit shows them with
    public Material(long stageId, Prim parent, string name, long materialId, Color color, double transparency) : base(stageId, name, parent)
    {
        PrimType = PrimType.Material;
        Kind = PrimKind.None;
        Id = materialId;
        Attributes = new MaterialAttributes();
        surface = new SurfaceDescription();
        setShading(color, transparency);
        applySurface();
    }

    // constructor for drawings
    public Material(long stageId, Prim parent, Autodesk.Revit.DB.View view, string name, string imagePath) : base(stageId, name, parent)
    {
        PrimType = PrimType.Material;
        Kind = PrimKind.None;
        Id = view.Id.GetValue();
        Attributes = new MaterialAttributes();
        setOmniPbr();
        Attributes.Assets.Add(OmniPBR.AlbedoMap, imagePath);
        InUse = true;
    }

    public Material(long stageId, Prim parent, string name) : base(stageId, name, parent)
    {
        PrimType = PrimType.Material;
        Kind = PrimKind.None;
        Id = -1;
        Attributes = new MaterialAttributes();
        setOmniPbr();
        InUse = true;
    }

    // private copy constructor
    private Material(long stageId, Prim parent, Material material) : base(stageId, material.Name, parent)
    {
        PrimType = PrimType.Material;
        Kind = PrimKind.None;
        Path = Parent.Path + "/" + Name;
        Id = material.Id;
        Attributes = new MaterialAttributes();
        foreach (KeyValuePair<string, string> pair in material.Attributes.Assets)
        {
            Attributes.Assets.Add(pair.Key, pair.Value); // assets are relative so shouldnt need adjustment
        }
        foreach (KeyValuePair<string, bool> pair in material.Attributes.Booleans)
        {
            Attributes.Booleans.Add(pair.Key, pair.Value);
        }
        foreach (KeyValuePair<string, int> pair in material.Attributes.Integers)
        {
            Attributes.Integers.Add(pair.Key, pair.Value);
        }
        foreach (KeyValuePair<string, float> pair in material.Attributes.Floats)
        {
            Attributes.Floats.Add(pair.Key, pair.Value);
        }
        foreach (KeyValuePair<string, usd.exporter.revit.GfVec2f> pair in material.Attributes.GfVec2fs)
        {
            usd.exporter.revit.GfVec2f v2fs = new usd.exporter.revit.GfVec2f(pair.Value.x, pair.Value.y);
            Attributes.GfVec2fs.Add(pair.Key, v2fs);
        }
        foreach (KeyValuePair<string, usd.exporter.revit.GfVec3f> pair in material.Attributes.GfVec3fs)
        {
            usd.exporter.revit.GfVec3f v3fs = new usd.exporter.revit.GfVec3f(pair.Value.x, pair.Value.y, pair.Value.z);
            Attributes.GfVec3fs.Add(pair.Key, v3fs);
        }
        foreach (KeyValuePair<string, SurfaceMap> pair in material.Attributes.Transforms)
        {
            Attributes.Transforms.Add(pair.Key, pair.Value);
        }
        Attributes.PreviewOpacity = material.Attributes.PreviewOpacity;
        AssetPath = material.AssetPath;
        Module = material.Module;
    }

    public override void Write(long stageId)
    {
        if (InUse)
        {
            bool exists = false;
            if (this.AssetPath == OmniPBR.Path)
            {
                usd.exporter.revit.GfVec3f color =
                    Attributes.GfVec3fs.TryGetValue(OmniPBR.AlbedoColor, out usd.exporter.revit.GfVec3f albedoColor) ? albedoColor : defaultColor;
                float opacity = Attributes.Floats.TryGetValue(OmniPBR.OpacityAmount, out float opacityAmount) ? opacityAmount : OmniPBR.DefaultOpacity;
                opacity = clamp(opacity);
                float roughness = Attributes.Floats.TryGetValue(OmniPBR.RoughnessAmount, out float roughnessAmount) ? roughnessAmount : OmniPBR.DefaultRoughness;
                roughness = clamp(roughness);
                float metallic = Attributes.Floats.TryGetValue(OmniPBR.MetallicAmount, out float metallicAmount) ? metallicAmount : OmniPBR.DefaultMetallic;
                metallic = clamp(metallic);
                usd.exporter.revit.core.defineOmniPbrMaterial(stageId, Path, color, opacity, roughness, metallic);
            }
            else if (this.AssetPath == OmniGlass.Path)
            {
                usd.exporter.revit.GfVec3f color = Attributes.GfVec3fs.TryGetValue(OmniGlass.GlassColor, out usd.exporter.revit.GfVec3f glassColor) ? glassColor : new usd.exporter.revit.GfVec3f(1.0f, 1.0f, 1.0f);
                float ior = Attributes.Floats.TryGetValue(OmniGlass.Ior, out float iorValue) ? iorValue : OmniGlass.DefaultIor;
                ior = clamp(ior, 1.0f, 4.0f);
                float roughness = Attributes.Floats.TryGetValue(OmniGlass.RoughnessAmount, out float roughnessAmount) ? roughnessAmount : OmniGlass.DefaultRoughness;
                roughness = clamp(roughness);
                usd.exporter.revit.core.defineOmniGlassMaterial(stageId, Path, color, ior, roughness);
                if (Attributes.PreviewOpacity.HasValue)
                {
                    usd.exporter.revit.core.setMaterialOpacity(stageId, Path, clamp(Attributes.PreviewOpacity.Value));
                }
            }
            else
            {
                usd.exporter.revit.core.createMaterial(stageId, Parent.Path, Name);
                usd.exporter.revit.core.createMdlShader(stageId, Path, "MdlShader", AssetPath, Module, true);
            }
            if (exists)
            {
                pxr.usd.prim.setPrimToOver(stageId, Path);
            }
            Attributes.Write(stageId, Path);
            base.Write(stageId);
        }
    }

    private static float clamp(float value, float min = 0.0f, float max = 1.0f)
    {
        return (value > max) ? max : (value < min) ? min : value;
    }

    public Material CopyTo(Prim prim)
    {
        Material material = null;
        if (!prim.HasChild(this.Name))
        {
            material = new Material(prim.StageId, prim, this);
        }
        else
        {
            material = prim.GetChild(this.Name) as Material;
        }
        return material;
    }

    // Type of the appearance asset -> a property that only this type has, and the reader that fills the surface.
    private static readonly List<(string Schema, string KeyProperty, Action<Material, Asset> Read)> schemas = new List<(string, string, Action<Material, Asset>)>() {
        ("GenericSchema", Generic.GenericDiffuse, (m, a) => m.getGenericAttributes(a)),
        ("PrismMetalSchema", AdvancedMetal.MetalF0, (m, a) => m.getPrismMetalAttributes(a)),
        ("PrismLayeredSchema", AdvancedLayered.LayeredDiffuse, (m, a) => m.getPrismLayeredAttributes(a)),
        ("PrismOpaqueSchema", AdvancedOpaque.OpaqueAlbedo, (m, a) => m.getPrismOpaqueAttributes(a)),
        ("PrismTransparentSchema", AdvancedTransparent.TransparentColor, (m, a) => m.getPrismTransparentAttributes(a)),
        ("PrismGlazingSchema", AdvancedGlazing.GlazingTransmissionColor, (m, a) => m.getPrismGlazingAttributes(a)),
        ("MasonryCMUSchema", MasonryCMU.MasonryCMUColor, (m, a) => m.getMasonryCmuAttributes(a)),
        ("MetalSchema", Metal.MetalColor, (m, a) => m.getMetalAttributes(a)),
        ("MirrorSchema", Mirror.MirrorTintcolor, (m, a) => m.getMirrorAttributes(a)),
        ("ConcreteSchema", Concrete.ConcreteColor, (m, a) => m.getConcreteAttributes(a)),
        ("PlasticVinylSchema", PlasticVinyl.PlasticvinylColor, (m, a) => m.getPlasticVinylAttributes(a)),
        ("StoneSchema", Stone.StoneColor, (m, a) => m.getStoneAttributes(a)),
        ("WallPaintSchema", WallPaint.WallpaintColor, (m, a) => m.getWallPaintAttributes(a)),
        ("HardwoodSchema", Hardwood.HardwoodColor, (m, a) => m.getHardwoodAttributes(a)),
        ("SolidGlassSchema", SolidGlass.SolidglassTransmittanceCustomColor, (m, a) => m.getSolidGlassAttributes(a)),
        ("GlazingSchema", Glazing.GlazingTransmittanceMap, (m, a) => m.getGlazingAttributes(a)),
        ("CeramicSchema", Ceramic.CeramicColor, (m, a) => m.getCeramicAttributes(a)),
        ("WaterSchema", Water.WaterTintColor, (m, a) => m.getWaterAttributes(a)),
        ("MetallicPaintSchema", MetallicPaint.MetallicpaintBaseColor, (m, a) => m.getMetallicPaintAttributes(a)),
    };

    // what was read from the asset, independent of the shaders it is written to
    private SurfaceDescription surface;
    private readonly List<string> skipped = new List<string>();

    private void processSource(MaterialSource source)
    {
        string type = "no appearance asset";
        Action<Material, Asset> read = findReader(source.Asset, ref type);
        surface = new SurfaceDescription();
        if (read != null)
        {
            try
            {
                read(this, source.Asset);
                if (getBoolean(source.Asset, Generic.CommonTintToggle))
                {
                    surface.Tint = getColor(source.Asset, Generic.CommonTintColor);
                }
            }
            catch (Exception e)
            {
                skipped.Add($"failed to read the appearance, the shading color is used: {e.Message}");
                surface = new SurfaceDescription();
                Textures.Clear();
                read = null;
            }
        }
        if (read == null)
        {
            setShading(source.Material.Color, source.Material.Transparency / 100.0);
        }
        applySurface();
        usd.exporter.revit.log.info($"[MATERIAL] {Id} \"{source.Material.Name}\" | {type} | {surface} | skipped: {(skipped.Count == 0 ? "-" : string.Join("; ", skipped))}");
    }

    // BaseSchema is missing in some library assets: then the name of the asset and the set of its properties are used.
    private Action<Material, Asset> findReader(Asset asset, ref string type)
    {
        if (asset == null)
        {
            return null;
        }
        string baseSchema = (asset.FindByName("BaseSchema") as AssetPropertyString)?.Value ?? string.Empty;
        type = $"BaseSchema \"{baseSchema}\", asset \"{asset.Name}\"";
        foreach (string name in new string[] { baseSchema, asset.Name })
        {
            foreach (var schema in schemas)
            {
                if (name == schema.Schema || name + "Schema" == schema.Schema)
                {
                    return schema.Read;
                }
            }
        }
        foreach (var schema in schemas)
        {
            if (asset.FindByName(schema.KeyProperty) != null)
            {
                type += $", {schema.Schema} by its properties";
                return schema.Read;
            }
        }
        skipped.Add("unknown type of the appearance asset, the shading color is used");
        return null;
    }

    // Surface of the shading color of Revit ("Graphics" tab). transparency: 0..1
    private void setShading(Revit.Color color, double transparency)
    {
        if (color != null && color.IsValid)
        {
            surface.Color = toLinear(color.Red / 255.0, color.Green / 255.0, color.Blue / 255.0);
        }
        surface.Glass = transparency > 0.1;
        if (transparency > 0)
        {
            surface.Opacity = (float)(1.0 - transparency);
        }
    }

    // The only place where the description of the surface becomes inputs of the shaders. All colors are linear.
    private void applySurface()
    {
        convertHeightMap(surface.NormalMap);
        usd.exporter.revit.GfVec3f? tinted = null;
        if (surface.Color != null || surface.Tint != null)
        {
            tinted = multiply(surface.Color ?? (surface.Glass ? white : defaultColor), surface.Tint ?? white);
        }
        if (surface.Glass)
        {
            setOmniGlass();
            add(Attributes.GfVec3fs, OmniGlass.GlassColor, tinted);
            add(Attributes.GfVec3fs, OmniGlass.ReflectionColor, surface.ReflectionColor);
            add(Attributes.Floats, OmniGlass.Ior, surface.Ior);
            add(Attributes.Floats, OmniGlass.RoughnessAmount, surface.Roughness);
            add(Attributes.Floats, OmniGlass.Absorbtion, surface.Depth);
            Attributes.PreviewOpacity = surface.Opacity;
            addMap(OmniGlass.GlassMap, surface.ColorMap);
            addMap(OmniGlass.RoughnessMap, surface.RoughnessMap);
            addMap(OmniGlass.NormalMap, surface.NormalMap);
            if (surface.NormalMap != null)
            {
                add(Attributes.Floats, OmniGlass.NormalAmount, surface.NormalAmount);
            }
        }
        else
        {
            setOmniPbr();
            if (surface.ColorMap == null)
            {
                add(Attributes.GfVec3fs, OmniPBR.AlbedoColor, tinted);
            }
            else
            {
                add(Attributes.GfVec3fs, OmniPBR.AlbedoColor, surface.Color);
                add(Attributes.GfVec3fs, OmniPBR.AlbedoTint, surface.Tint);
            }
            add(Attributes.Floats, OmniPBR.RoughnessAmount, surface.Roughness);
            add(Attributes.Floats, OmniPBR.MetallicAmount, surface.Metallic);
            add(Attributes.Floats, OmniPBR.SpecularAmount, surface.Specular);
            add(Attributes.Floats, OmniPBR.OpacityAmount, surface.Opacity);
            add(Attributes.Floats, OmniPBR.NormalAmount, surface.NormalAmount);
            if (surface.EmissiveIntensity > 0)
            {
                Attributes.Booleans.Add(OmniPBR.EmissiveOn, true);
                add(Attributes.Floats, OmniPBR.EmissiveIntensity, surface.EmissiveIntensity);
                add(Attributes.GfVec3fs, OmniPBR.EmissiveColor, surface.EmissiveColor);
            }
            addMap(OmniPBR.AlbedoMap, surface.ColorMap);
            addMap(OmniPBR.NormalMap, surface.NormalMap);
            addMap(OmniPBR.RoughnessMap, surface.RoughnessMap);
            addMap(OmniPBR.MetallicMap, surface.MetallicMap);
            addMap(OmniPBR.OpacityMap, surface.OpacityMap);
            addMap(OmniPBR.EmissiveMaskMap, surface.EmissiveMap);
        }

        // MDL has one transform for all the maps of a material: the one of the color map, otherwise of the first map.
        // UsdPreviewSurface has one for every map (Attributes.Transforms).
        SurfaceMap first = Attributes.Transforms.Values.FirstOrDefault();
        if (first != null)
        {
            Attributes.GfVec2fs.Add(OmniPBR.TextureTranslate, first.Translate);
            Attributes.GfVec2fs.Add(OmniPBR.TextureScale, first.Scale);
            if (!first.Rotate.Equals(0f))
            {
                // Revit turns the image clockwise, MDL counter-clockwise
                Attributes.Floats.Add(OmniPBR.TextureRotation, -first.Rotate);
            }
        }
    }

    // An image with a fade below 100 % is replaced by the image mixed with the base color, as Revit shows it
    private void fadeColorMap(Asset asset, string colorName, string fadeName)
    {
        SurfaceMap map = surface.ColorMap;
        float fade = getFloat(asset, fadeName) ?? 1.0f;
        if (map == null || fade >= 0.999f || !(find(asset, colorName) is AssetPropertyDoubleArray4d property))
        {
            return;
        }
        IList<double> c = property.GetValueAsDoubles();
        Textures.Remove(this.TextureFolderAbsolute + System.IO.Path.GetFileName(map.Path));
        map.Path = addTexture(FadedImage.Plan(map.SourceFile, c[0], c[1], c[2], fade), "albedo_faded");
        map.SourceFile += $" (fade {Math.Round(fade * 100)} %)";
    }

    // A height map is replaced by a normal map made from it
    private void convertHeightMap(SurfaceMap map)
    {
        if (map == null || !NormalMap.IsHeight(map.SourceFile))
        {
            return;
        }
        Textures.Remove(this.TextureFolderAbsolute + System.IO.Path.GetFileName(map.Path));
        map.Path = addTexture(NormalMap.Plan(map.SourceFile, map.DepthX, map.DepthY), "normal");
        map.SourceFile += " (height)";
    }

    private static readonly usd.exporter.revit.GfVec3f white = new usd.exporter.revit.GfVec3f(1f, 1f, 1f);
    private static readonly usd.exporter.revit.GfVec3f defaultColor = toLinear(225 / 255.0, 225 / 255.0, 225 / 255.0);

    private static usd.exporter.revit.GfVec3f multiply(usd.exporter.revit.GfVec3f a, usd.exporter.revit.GfVec3f b)
    {
        return new usd.exporter.revit.GfVec3f(a.x * b.x, a.y * b.y, a.z * b.z);
    }

    private static void add<T>(Dictionary<string, T> values, string key, T? value)
        where T : struct
    {
        if (value.HasValue)
        {
            values.Add(key, value.Value);
        }
    }

    private void addMap(string key, SurfaceMap map)
    {
        if (map == null)
        {
            return;
        }
        Attributes.Assets.Add(key, map.Path);
        if (map.HasTransform)
        {
            Attributes.Transforms.Add(key, map);
        }
    }

    private void setOmniPbr()
    {
        AssetPath = OmniPBR.Path;
        Module = OmniPBR.Module;
    }
    private void setOmniGlass()
    {
        AssetPath = OmniGlass.Path;
        Module = OmniGlass.Module;
    }

    // --- Reading of asset properties: a missing property is recorded, it does not stop the reading ---

    private AssetProperty find(Asset asset, string name)
    {
        AssetProperty property = asset.FindByName(name);
        if (property == null)
        {
            skipped.Add($"no property {name}");
        }
        return property;
    }

    private float? getFloat(Asset asset, string name)
    {
        switch (find(asset, name))
        {
            case AssetPropertyDouble d:
                return (float)d.Value;
            case AssetPropertyFloat f:
                return f.Value;
            case AssetPropertyDistance distance:
                return (float)distance.Value;
            case AssetPropertyInteger i:
                return i.Value;
            default:
                return null;
        }
    }

    private static bool getBoolean(Asset asset, string name)
    {
        return (asset.FindByName(name) as AssetPropertyBoolean)?.Value ?? false;
    }

    // sRGB color of Revit as a linear color; doubles, because GetValueAsColor cuts the values to whole numbers
    private usd.exporter.revit.GfVec3f? getColor(Asset asset, string name)
    {
        if (find(asset, name) is AssetPropertyDoubleArray4d property)
        {
            IList<double> c = property.GetValueAsDoubles();
            return toLinear(c[0], c[1], c[2]);
        }
        return null;
    }

    private static usd.exporter.revit.GfVec3f toLinear(double red, double green, double blue)
    {
        return usd.exporter.revit.core.sRgbToLinear(new usd.exporter.revit.GfVec3f(clamp((float)red), clamp((float)green), clamp((float)blue)));
    }

    private static Asset getConnectedAsset(AssetProperty property)
    {
        return property?.GetAllConnectedProperties().OfType<Asset>().FirstOrDefault();
    }

    // Image connected to a property; null when there is none or when it is not an image (procedural maps)
    private SurfaceMap getMap(Asset asset, string name, string fileName)
    {
        Asset connected = getConnectedAsset(asset.FindByName(name));
        if (connected == null)
        {
            return null;
        }
        if (!((connected.FindByName("unifiedbitmap_Bitmap") ?? connected.FindByName("bumpmap_Bitmap")) is AssetPropertyString bitmap))
        {
            skipped.Add($"{name}: procedural map {connected.Name}");
            return null;
        }
        string file = findTexture(bitmap.Value);
        if (file == string.Empty)
        {
            skipped.Add($"{name}: image not found \"{bitmap.Value}\"");
            return null;
        }
        SurfaceMap map = new SurfaceMap(addTexture(file, fileName), file);
        setTransform(map, connected);
        return map;
    }

    // Image of the Autodesk library by its relative name
    private SurfaceMap getLibraryMap(string autodeskFileName, string fileName)
    {
        string path = MaterialManager.ADSKtextures + autodeskFileName;
        if (string.IsNullOrEmpty(autodeskFileName) || !File.Exists(path))
        {
            skipped.Add($"image not found \"{path}\"");
            return null;
        }
        return new SurfaceMap(addTexture(path, fileName), path);
    }

    private SurfaceMap getLibraryMap(Asset asset, string name, string fileName)
    {
        return find(asset, name) is AssetPropertyString property ? getLibraryMap(property.Value, fileName) : null;
    }

    private string addTexture(string path, string fileName)
    {
        string extension = System.IO.Path.GetExtension(path);
        Textures[this.TextureFolderAbsolute + fileName + extension] = path.Replace("\\", "/");
        return this.TextureFolderRelative + fileName + extension;
    }

    // Full path of an image: a path, a path relative to the Autodesk library or several of them separated by "|"
    private static string findTexture(string path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return string.Empty;
        }
        if (File.Exists(path))
        {
            return path;
        }
        foreach (string part in Enumerable.Reverse(path.Replace("/\\", "\\").Split('|')))
        {
            string name = part.Trim().Replace('/', '\\');
            if (name.Length == 0)
            {
                continue;
            }
            List<string> candidates = new List<string>() { name };
            if (name.Length < 2 || name[1] != ':')
            {
                candidates.Add(MaterialManager.ADSKtextures + name);
                for (int i = 3; i > 0; i--)
                {
                    candidates.Add($@"{MaterialManager.ADSKtextures}{i}\Mats\{name}");
                }
            }
            string found = candidates.FirstOrDefault(c => System.IO.Path.IsPathRooted(c) && File.Exists(c));
            if (found != null)
            {
                return found;
            }
        }
        return string.Empty;
    }

    private static void setTransform(SurfaceMap map, Asset asset)
    {
        double offsetX = getFeet(asset, "texture_RealWorldOffsetX", 0);
        double offsetY = getFeet(asset, "texture_RealWorldOffsetY", 0);
        double sizeX = getFeet(asset, "texture_RealWorldScaleX", 1);
        double sizeY = getFeet(asset, "texture_RealWorldScaleY", 1);
        // Texture rotation in degrees (Appearance -> Image -> Transforms -> Rotation)
        map.Rotate = (float)((asset.FindByName("texture_WAngle") as AssetPropertyDouble)?.Value ?? 0);

        // Revit moves the image along the surface and turns it around the moved origin:
        // st' = scale * rotate * (st - offset), so the translation is -scale * rotate * offset
        double angle = map.Rotate * Math.PI / 180.0;
        double turnedX = offsetX * Math.Cos(angle) - offsetY * Math.Sin(angle);
        double turnedY = offsetX * Math.Sin(angle) + offsetY * Math.Cos(angle);
        double transX = sizeX.Equals(0) ? offsetX : fraction(-turnedX / sizeX);
        double transY = sizeY.Equals(0) ? offsetY : fraction(-turnedY / sizeY);

        map.HasTransform = true;
        map.Translate = new usd.exporter.revit.GfVec2f((float)transX, (float)transY);
        map.Scale = new usd.exporter.revit.GfVec2f((float)(sizeX.Equals(0) ? 0 : 1 / sizeX), (float)(sizeY.Equals(0) ? 0 : 1 / sizeY));
    }

    // the image repeats, so only the part of the translation below one tile matters
    private static double fraction(double value)
    {
        return Math.Abs(value) < 1e-9 ? 0 : value - Math.Floor(value);
    }

    private static double getFeet(Asset asset, string name, double defaultValue)
    {
        return asset.FindByName(name) is AssetPropertyDistance d ? UnitUtils.Convert(d.Value, d.GetUnitTypeId(), UnitTypeId.Feet) : defaultValue;
    }

    private void readColor(Asset asset, string name)
    {
        surface.Color = getColor(asset, name);
        surface.ColorMap = getMap(asset, name, "albedo");
        if (surface.ColorMap == null)
        {
            surface.Color = getProceduralColor(getConnectedAsset(asset.FindByName(name))) ?? surface.Color;
        }
    }

    // The main color of a procedural map, its pattern is not exported (linear):
    // tiles - the tile and grout colors mixed by their areas, checker - the average of the two colors.
    private usd.exporter.revit.GfVec3f? getProceduralColor(Asset map)
    {
        if (map == null || map.FindByName("unifiedbitmap_Bitmap") != null)
        {
            return null;
        }
        if (map.Name == "TileSchema")
        {
            usd.exporter.revit.GfVec3f? tile = getColor(map, "tile_BrickColor");
            usd.exporter.revit.GfVec3f? grout = getColor(map, "tile_MortarColor");
            if (tile == null || grout == null)
            {
                return null;
            }
            double share = tileShare(map, "tile_HorizontalCount", "tile_HorizontalGap", "texture_RealWorldScaleX")
                * tileShare(map, "tile_VerticalCount", "tile_VerticalGap", "texture_RealWorldScaleY");
            skipped.Add($"procedural map TileSchema: tile color on {Math.Round(share * 100)} % of the area, grout on the rest");
            return mix(tile.Value, grout.Value, share);
        }
        if (map.Name == "CheckerSchema")
        {
            usd.exporter.revit.GfVec3f? first = getColor(map, "checker_color1");
            usd.exporter.revit.GfVec3f? second = getColor(map, "checker_color2");
            if (first == null || second == null)
            {
                return null;
            }
            skipped.Add("procedural map CheckerSchema: average of the two colors");
            return mix(first.Value, second.Value, 0.5);
        }
        return null;
    }

    // The part of the size of a tile that is not grout, along one direction of the image
    private double tileShare(Asset map, string countName, string gapName, string sizeName)
    {
        double count = getFloat(map, countName) ?? 4.0;
        double size = getFeet(map, sizeName, 1.0);
        // the gap is a length; when Revit gives a number it is in inches, the unit of the Autodesk library
        AssetProperty gapProperty = map.FindByName(gapName);
        double gap = gapProperty is AssetPropertyDistance ? getFeet(map, gapName, 0)
            : gapProperty is AssetPropertyDouble d ? d.Value / 12.0 : gapProperty is AssetPropertyFloat f ? f.Value / 12.0 : 0;
        if (count <= 0 || size <= 0)
        {
            return 1.0;
        }
        double pitch = size / count;
        return Math.Max(0.0, Math.Min(1.0, (pitch - gap) / pitch));
    }

    private static usd.exporter.revit.GfVec3f mix(usd.exporter.revit.GfVec3f a, usd.exporter.revit.GfVec3f b, double share)
    {
        return new usd.exporter.revit.GfVec3f((float)(a.x * share + b.x * (1 - share)), (float)(a.y * share + b.y * (1 - share)), (float)(a.z * share + b.z * (1 - share)));
    }

    // A second relief of a type (finish bumps or relief pattern), read when the type chose an image for it.
    // USD has one normal map: when the first relief is there already, the second is reported in the log.
    private void readFinishBump(Asset asset, string choiceName, string mapName, string amountName, int imageChoice)
    {
        int choice = getEnumOrIntValue(asset, choiceName);
        if (choice <= 0)
        {
            return;
        }
        if (surface.NormalMap != null)
        {
            skipped.Add($"{choiceName}: second relief, USD has one normal map");
        }
        else if (choice == imageChoice)
        {
            readNormal(asset, mapName, getFloat(asset, amountName));
        }
        else
        {
            skipped.Add($"{choiceName}: procedural relief {choice}");
        }
    }

    // amount: strength of the bump, null = the one of the connected image
    private void readNormal(Asset asset, string name, float? amount = null)
    {
        surface.NormalMap = getMap(asset, name, "normal");
        if (surface.NormalMap != null)
        {
            Asset connected = getConnectedAsset(asset.FindByName(name));
            double? imageAmount = (connected.FindByName("unifiedbitmap_RGBAmount") as AssetPropertyDouble)?.Value;
            if (NormalMap.IsHeight(surface.NormalMap.SourceFile))
            {
                // the depth is a part of the normal map
                double depth = getFeet(connected, "bumpmap_Depth", 0);
                if (depth > 0)
                {
                    surface.NormalMap.DepthX = depth * Math.Abs(surface.NormalMap.Scale.x);
                    surface.NormalMap.DepthY = depth * Math.Abs(surface.NormalMap.Scale.y);
                }
            }
            else
            {
                imageAmount = imageAmount ?? (connected.FindByName("bumpmap_NormalScale") as AssetPropertyDouble)?.Value;
            }
            surface.NormalAmount = amount ?? (float)(imageAmount ?? 1.0);
        }
    }

    // Colors of the lists of the glass assets: clear, green, gray, blue, blue-green, bronze (PreviewColor.xml of the Autodesk library)
    private static readonly double[][] glassColors =
    {
        new[] { 0.858, 0.893, 0.879 }, new[] { 0.676, 0.797, 0.737 }, new[] { 0.451, 0.449, 0.472 },
        new[] { 0.367, 0.514, 0.651 }, new[] { 0.654, 0.788, 0.772 }, new[] { 0.583, 0.516, 0.467 }
    };

    // Color chosen in a list; the last item of the list is the custom color
    private usd.exporter.revit.GfVec3f? getListColor(Asset asset, string listName, double[][] colors, string customName)
    {
        int index = getEnumOrIntValue(asset, listName);
        return index >= 0 && index < colors.Length ? toLinear(colors[index][0], colors[index][1], colors[index][2]) : getColor(asset, customName);
    }

    private void readGlass(Asset asset, string colorName)
    {
        surface.Glass = true;
        surface.Color = getColor(asset, colorName);
    }

    // --- Readers of the types: they only fill the surface ---

    private void getGenericAttributes(Asset asset)
    {
        float transparency = getFloat(asset, Generic.GenericTransparency) ?? 0;
        if (transparency > 0)
        {
            readGlass(asset, Generic.GenericDiffuse);
            surface.Depth = transparency;
            surface.Opacity = 1.0f - transparency;
            surface.ColorMap = getMap(asset, Generic.GenericTransparency, "glass");
            surface.Ior = getFloat(asset, Generic.GenericRefractionIndex);
            return;
        }
        readColor(asset, Generic.GenericDiffuse);
        fadeColorMap(asset, Generic.GenericDiffuse, "generic_diffuse_image_fade");
        readNormal(asset, Generic.GenericBumpMap, getFloat(asset, Generic.GenericBumpAmount));
        surface.RoughnessMap = getMap(asset, Generic.GenericGlossiness, "roughness") ?? getMap(asset, Generic.GenericReflectivityAt90deg, "roughness") ?? getMap(asset, Generic.GenericReflectivityAt0deg, "roughness");
        surface.OpacityMap = getMap(asset, Generic.GenericCutoutOpacity, "opacity");
        if (surface.OpacityMap != null)
        {
            surface.Opacity = getFloat(asset, Generic.GenericCutoutOpacity);
        }
        surface.EmissiveIntensity = getFloat(asset, Generic.GenericSelfIllumLuminance);
        if (surface.EmissiveIntensity > 0)
        {
            surface.EmissiveMap = getMap(asset, Generic.GenericSelfIllumFilterMap, "emissive");
            usd.exporter.revit.GfVec3f color = getColorFromTemp(getFloat(asset, Generic.GenericSelfIllumColorTemperature) ?? 6500);
            surface.EmissiveColor = toLinear(color.x, color.y, color.z);
        }
    }
    private void getPrismMetalAttributes(Asset asset)
    {
        readColor(asset, AdvancedMetal.MetalF0);
        surface.Roughness = getFloat(asset, AdvancedMetal.SurfaceRoughness);
        surface.OpacityMap = getMap(asset, AdvancedMetal.SurfaceCutout, "opacity");
        readNormal(asset, AdvancedMetal.SurfaceNormal);
        surface.Metallic = 1.0f;
        surface.Specular = 0.5f;
    }
    private void getPrismLayeredAttributes(Asset asset)
    {
        readColor(asset, AdvancedLayered.LayeredDiffuse);
        readNormal(asset, AdvancedLayered.LayeredNormal);
        if (surface.NormalMap == null)
        {
            readNormal(asset, "surface_normal");
        }
        surface.Roughness = getFloat(asset, AdvancedLayered.LayeredRoughness);
    }
    private void getPrismOpaqueAttributes(Asset asset)
    {
        readColor(asset, AdvancedOpaque.OpaqueAlbedo);
        surface.RoughnessMap = getMap(asset, AdvancedOpaque.SurfaceAlbedo, "roughness");
        readNormal(asset, AdvancedOpaque.SurfaceNormal);
        surface.OpacityMap = getMap(asset, AdvancedOpaque.SurfaceCutout, "opacity");
        if (getBoolean(asset, AdvancedOpaque.OpaqueEmission))
        {
            surface.EmissiveIntensity = getFloat(asset, AdvancedOpaque.OpaqueLuminance);
            surface.EmissiveColor = getColor(asset, AdvancedOpaque.OpaqueLuminanceModifier);
        }
    }
    private void getPrismTransparentAttributes(Asset asset)
    {
        readGlass(asset, AdvancedTransparent.TransparentColor);
        surface.Ior = getFloat(asset, AdvancedTransparent.TransparentIor);
        surface.Depth = getFloat(asset, AdvancedTransparent.TransparentDistance);
    }
    private void getPrismGlazingAttributes(Asset asset)
    {
        readGlass(asset, AdvancedGlazing.GlazingTransmissionColor);
        surface.ReflectionColor = getColor(asset, AdvancedGlazing.GlazingF0);
        surface.Roughness = getFloat(asset, AdvancedGlazing.GlazingTransmissionRoughness);
    }
    private void getMasonryCmuAttributes(Asset asset)
    {
        readColor(asset, MasonryCMU.MasonryCMUColor);
        readNormal(asset, MasonryCMU.MasonryCMUPatternMap, getFloat(asset, "masonrycmu_pattern_height"));
    }
    private void getMetalAttributes(Asset asset)
    {
        readColor(asset, Metal.MetalColor);
        surface.OpacityMap = getMap(asset, Metal.MetalPerforationsShader, "opacity");
        switch (getEnumOrIntValue(asset, Metal.MetalPattern))
        {
            case 1:
                surface.NormalMap = getLibraryMap(asset, "brush_def_map", "normal");
                break;
            case 2:
                surface.NormalMap = getLibraryMap(asset, "bump_diamond_map", "normal");
                break;
            case 3:
                surface.NormalMap = getLibraryMap(asset, "bump_checker_map", "normal");
                break;
            case 4:
                readNormal(asset, Metal.MetalPatternShader, getFloat(asset, Metal.MetalPatternHeight));
                break;
            default:
                break;
        }
        surface.Metallic = 0.76f;
        surface.Specular = 0.5f;
    }
    private void getMirrorAttributes(Asset asset)
    {
        surface.Color = getColor(asset, Mirror.MirrorTintcolor);
        surface.Metallic = 1.0f;
        surface.Roughness = 0.0f;
    }
    private void getConcreteAttributes(Asset asset)
    {
        readColor(asset, Concrete.ConcreteColor);
        surface.ColorMap = surface.ColorMap ?? getMap(asset, Concrete.ConcreteBmMap, "albedo"); // curveball it could also be this
        float? normalAmount = getFloat(asset, Concrete.ConcreteBumpAmount);
        switch (getEnumOrIntValue(asset, Concrete.ConcreteFinish))
        {
            case 0:
                surface.NormalMap = getLibraryMap(asset, "broom_straight", "normal");
                surface.NormalAmount = normalAmount;
                break;
            case 1:
                surface.NormalMap = getLibraryMap(asset, "broom_curved", "normal");
                surface.NormalAmount = normalAmount;
                break;
            case 4: // no 2 no 3??
                readNormal(asset, Concrete.ConcreteBumpMap, normalAmount);
                break;
            default:
                break;
        }
    }
    private void getPlasticVinylAttributes(Asset asset)
    {
        readColor(asset, PlasticVinyl.PlasticvinylColor);
        readNormal(asset, PlasticVinyl.PlasticvinylBumpMap, getFloat(asset, PlasticVinyl.PlasticvinylBumpAmount));
        // relief pattern: none, custom image
        readFinishBump(asset, "plasticvinyl_pattern", "plasticvinyl_pattern_map", "plasticvinyl_pattern_amount", 1);
        if (getEnumOrIntValue(asset, PlasticVinyl.PlasticvinylType) == 1) // transparent
        {
            surface.Opacity = 0.5f;
        }
        surface.Roughness = fromList(getEnumOrIntValue(asset, PlasticVinyl.PlasticvinylApplication), null, 0.1f, 0.9f); // -, glossy, matte
    }
    private void getStoneAttributes(Asset asset)
    {
        readColor(asset, Stone.StoneColor);
        readNormal(asset, Stone.StonePatternMap, getFloat(asset, "stone_pattern_amount"));
        // finish bumps: none, polished granite, stone wall, glossy marble (images of the Autodesk library), custom image
        int finish = getEnumOrIntValue(asset, "stone_bump");
        if (surface.NormalMap == null && finish >= 1 && finish <= 3)
        {
            surface.NormalMap = getLibraryMap(asset, new[] { "granite_tex", "stonewall_tex", "marble_tex" }[finish - 1], "normal");
            surface.NormalAmount = (surface.NormalMap == null) ? null : getFloat(asset, "stone_bump_amount");
        }
        else
        {
            readFinishBump(asset, "stone_bump", "stone_bump_map", "stone_bump_amount", 4);
        }
    }
    private void getWallPaintAttributes(Asset asset)
    {
        readColor(asset, WallPaint.WallpaintColor);
        surface.Roughness = fromList(getEnumOrIntValue(asset, WallPaint.WallpaintFinish), 0.9f, 0.8f, 0.7f, 0.5f, 0.3f, 0.1f); // flat matte, egg shell, platinum, pearl, semi-gloss, gloss
    }
    private void getHardwoodAttributes(Asset asset)
    {
        readColor(asset, Hardwood.HardwoodColor);
        readNormal(asset, Hardwood.HardwoodImperfectionsShader, getFloat(asset, Hardwood.HardwoodImperfectionsAmount));
        surface.Roughness = fromList(getEnumOrIntValue(asset, Hardwood.HardwoodFinish), 0.2f, 0.4f, 0.6f, 0.8f); // glossy varnish, semi gloss, satin, unfinished
    }
    private void getSolidGlassAttributes(Asset asset)
    {
        surface.Glass = true;
        surface.Color = getListColor(asset, SolidGlass.SolidglassTransmittance, glassColors, SolidGlass.SolidglassTransmittanceCustomColor);
        surface.Roughness = getFloat(asset, SolidGlass.SolidglassGlossiness);
        if (getEnumOrIntValue(asset, SolidGlass.SolidglassBumpEnable) == 3) // none, rippled, wavy, custom
        {
            readNormal(asset, SolidGlass.SolidglassBumpMap, getFloat(asset, SolidGlass.SolidglassBumpAmount));
        }
        surface.Ior = getFloat(asset, SolidGlass.SolidglassRefractionIor);
    }
    private void getGlazingAttributes(Asset asset)
    {
        surface.Glass = true;
        surface.Color = getListColor(asset, Glazing.GlazingTransmittanceColor, glassColors, Glazing.GlazingTransmittanceMap);
        float? reflectance = getFloat(asset, Glazing.GlazingReflectance);
        if (reflectance.HasValue)
        {
            // Fresnel: reflectance at normal incidence = ((ior - 1) / (ior + 1))^2; the shaders accept 1..4
            double root = Math.Sqrt(clamp(reflectance.Value, 0.0f, 0.36f));
            surface.Ior = (float)((1 + root) / (1 - root));
        }
    }
    private void getCeramicAttributes(Asset asset)
    {
        readColor(asset, Ceramic.CeramicColor);
        readNormal(asset, Ceramic.CeramicPatternMap, getFloat(asset, Ceramic.CeramicPatternAmount));
        // finish bumps: none, wavy (procedural), custom image
        readFinishBump(asset, "ceramic_bump", "ceramic_bump_map", "ceramic_bump_amount", 2);
        surface.Roughness = fromList(getEnumOrIntValue(asset, Ceramic.CeramicApplication), 0.1f, 0.5f, 0.9f); // glossy, satin, matte
    }
    // Colors of the list of the water asset: tropical, algae, murky, reflecting pool, river, lake, ocean (PreviewColor.xml of the Autodesk library)
    private static readonly double[][] waterColors =
    {
        new[] { 0.200, 0.920, 0.770 }, new[] { 0.412, 0.490, 0.270 }, new[] { 0.486, 0.298, 0.078 }, new[] { 0.059, 0.071, 0.007 },
        new[] { 0.773, 0.773, 0.675 }, new[] { 0.098, 0.137, 0.019 }, new[] { 0.141, 0.357, 0.314 }
    };
    private void getWaterAttributes(Asset asset)
    {
        // a swimming pool has no color list, Revit shows it with the first color
        surface.Color = getEnumOrIntValue(asset, Water.WaterType) == 0
            ? toLinear(waterColors[0][0], waterColors[0][1], waterColors[0][2])
            : getListColor(asset, Water.WaterTintEnable, waterColors, Water.WaterTintColor);
        float? normalAmount = getFloat(asset, Water.WaterBumpAmount);
        switch (getEnumOrIntValue(asset, Water.WaterType))
        {
            case 0: // swimming pool
                surface.NormalMap = getLibraryMap(@"3\Mats\water_swimmingpool_bump.jpg", "normal");
                break;
            case 1: // reflecting pool
                surface.RoughnessMap = getLibraryMap(@"3\Mats\water_calm.png", "roughness");
                break;
            case 2: // stream / river
            case 3: // pond / lake
                surface.RoughnessMap = getLibraryMap(@"3\Mats\water_seacalm_rough.jpg", "roughness");
                surface.NormalMap = getLibraryMap(@"3\Mats\water_seacalm_bump.jpg", "normal");
                break;
            case 4: // sea or ocean
                surface.RoughnessMap = getLibraryMap(@"3\Mats\water_seawavy_rough.jpg", "roughness");
                surface.NormalMap = getLibraryMap(@"3\Mats\water_seawavy_norm.jpg", "normal");
                break;
            default:
                break;
        }
        surface.NormalAmount = (surface.NormalMap == null) ? null : normalAmount;
        // water lets the light through like glass; index of refraction and gloss of the Autodesk material
        surface.Glass = true;
        surface.Ior = 1.33f;
        surface.Roughness = 0.05f;
    }
    private void getMetallicPaintAttributes(Asset asset)
    {
        readColor(asset, MetallicPaint.MetallicpaintBaseColor);
        if (getEnumOrIntValue(asset, MetallicPaint.MetallicpaintFlecks) == 1)
        {
            surface.MetallicMap = getLibraryMap(@"3\Mats\Finishes.Painting.Paint.FLaking.Bump.jpg", "metallic");
        }
        if (getEnumOrIntValue(asset, MetallicPaint.MetallicpaintFinish) == 1)
        {
            surface.Roughness = getFloat(asset, MetallicPaint.MetallicpaintTopcoatGlossy);
        }
    }

    private static float? fromList(int index, params float?[] values)
    {
        return (index >= 0 && index < values.Length) ? values[index] : null;
    }

    private static int getEnumOrIntValue(Asset a, string prop)
    {
        AssetProperty ap = a.FindByName(prop);
        if (ap == null)
        {
            return -1;
        }
        else
        {
            if (ap is AssetPropertyEnum)
            {
                return ((AssetPropertyEnum)ap).Value;
            }
            else if (ap is AssetPropertyInteger)
            {
                return ((AssetPropertyInteger)ap).Value;
            }
            else
            {
                {
                    return -1;
                }
            }
        }
    }

    private static usd.exporter.revit.GfVec3f getColorFromTemp(double temperature)
    {
        float red = 0.0f;
        float green = 0.0f;
        float blue = 0.0f;
        double temp = temperature / 100;
        // calc red
        if (temp <= 66)
        {
            red = 1.0f;
        }
        else
        {
            double test = temp - 60;
            test = 329.698727446 * (Math.Pow(test, -0.1332047592));
            if (test < 0)
            {
                red = 0.0f;
            }
            else if (test > 255)
            {
                red = 1.0f;
            }
            else
            {
                red = (float)test / 255.0f;
            }
        }
        // calc green
        if (temp <= 66)
        {
            double test = temp;
            test = 99.4708025861 * Math.Log(test) - 161.1195681611;
            if (test < 0)
            {
                green = 0.0f;
            }
            else if (test >= 255)
            {
                green = 1.0f;
            }
            else
            {
                green = (float)test / 255.0f;
            }
        }
        else
        {
            double test = temp - 60;
            test = 288.1221695283 * (Math.Pow(test, -0.0755148492));
            if (test < 0)
            {
                green = 0.0f;
            }
            else if (test > 255)
            {
                green = 1.0f;
            }
            else
            {
                green = (float)test / 255.0f;
            }
        }
        // calc blue
        if (temp >= 66)
        {
            blue = 1.0f;
        }
        else
        {
            if (temp <= 19)
            {
                blue = 0;
            }
            else
            {
                double test = temp - 10;
                test = 138.5177312231 * Math.Log(test) - 305.0447927307;
                if (test < 0)
                {
                    blue = 0.0f;
                }
                else if (test > 255)
                {
                    blue = 1.0f;
                }
                else
                {
                    blue = (float)test / 255.0f;
                }
            }
        }
        return new usd.exporter.revit.GfVec3f(red, green, blue);
    }
}

// Image of a surface with its own transform (feet -> texture space)
internal class SurfaceMap
{
    public string Path;
    public string SourceFile;
    public bool HasTransform;
    public usd.exporter.revit.GfVec2f Translate;
    public usd.exporter.revit.GfVec2f Scale;
    public float Rotate;
    // depth of a height map as a part of the size of the image; 1 % when Revit gives only a relative amount
    public double DepthX = 0.01;
    public double DepthY = 0.01;

    public SurfaceMap(string path, string sourceFile)
    {
        Path = path;
        SourceFile = sourceFile;
    }
}

// What is known about the surface of a material, independent of the shaders it is written to. Colors are linear.
internal class SurfaceDescription
{
    public bool Glass;
    public usd.exporter.revit.GfVec3f? Color;
    public usd.exporter.revit.GfVec3f? Tint;
    public usd.exporter.revit.GfVec3f? ReflectionColor;
    public usd.exporter.revit.GfVec3f? EmissiveColor;
    public SurfaceMap ColorMap;
    public SurfaceMap NormalMap;
    public SurfaceMap RoughnessMap;
    public SurfaceMap MetallicMap;
    public SurfaceMap OpacityMap;
    public SurfaceMap EmissiveMap;
    public float? NormalAmount;
    public float? Roughness;
    public float? Metallic;
    public float? Specular;
    public float? Opacity;
    public float? Ior;
    public float? Depth;
    public float? EmissiveIntensity;

    public override string ToString()
    {
        List<string> values = new List<string>() { Glass ? "glass" : "pbr" };
        foreach (System.Reflection.FieldInfo field in GetType().GetFields())
        {
            object value = field.GetValue(this);
            if (value is usd.exporter.revit.GfVec3f v)
            {
                values.Add(FormattableString.Invariant($"{field.Name} {v.x:0.####} {v.y:0.####} {v.z:0.####}"));
            }
            else if (value is SurfaceMap map)
            {
                values.Add(FormattableString.Invariant($"{field.Name} \"{map.SourceFile}\" scale {map.Scale.x:0.####} {map.Scale.y:0.####} offset {map.Translate.x:0.####} {map.Translate.y:0.####} rotate {map.Rotate:0.##}"));
            }
            else if (value is float f)
            {
                values.Add(FormattableString.Invariant($"{field.Name} {f:0.####}"));
            }
        }
        return string.Join(", ", values);
    }
}

internal class MaterialAttributes
{
    public Dictionary<string, bool> Booleans = new Dictionary<string, bool>();
    public Dictionary<string, int> Integers = new Dictionary<string, int>();
    public Dictionary<string, float> Floats = new Dictionary<string, float>();
    public Dictionary<string, usd.exporter.revit.GfVec2f> GfVec2fs = new Dictionary<string, usd.exporter.revit.GfVec2f>();
    public Dictionary<string, usd.exporter.revit.GfVec3f> GfVec3fs = new Dictionary<string, usd.exporter.revit.GfVec3f>();
    public Dictionary<string, string> Assets = new Dictionary<string, string>();
    // key of the map -> its transform, in the order the maps were added (the color map is the first)
    public Dictionary<string, SurfaceMap> Transforms = new Dictionary<string, SurfaceMap>();
    // opacity of glass in UsdPreviewSurface
    public float? PreviewOpacity;

    // UsdPreviewSurface texture shaders of the maps
    private static readonly Dictionary<string, string> previewTextures =
        new Dictionary<string, string>() { { OmniPBR.AlbedoMap, "DiffuseColorTex" }, { OmniPBR.NormalMap, "NormalTex" }, { OmniPBR.RoughnessMap, "RoughnessTex" }, { OmniPBR.MetallicMap, "MetallicTex" }, { OmniPBR.OpacityMap, "OpacityTex" },
            { OmniGlass.GlassMap, "DiffuseColorTex" }, { OmniGlass.NormalMap, "NormalTex" }, { OmniGlass.RoughnessMap, "RoughnessTex" } };

    // the inputs of the UsdPreviewSurface for the maps of glass (OmniGlass has no Preview textures of its own)
    private static readonly Dictionary<string, string> previewGlassInputs =
        new Dictionary<string, string>() { { OmniGlass.GlassMap, "diffuseColor" }, { OmniGlass.NormalMap, "normal" }, { OmniGlass.RoughnessMap, "roughness" } };

    private List<string> alreadyWritten = new List<string>() { OmniGlass.GlassColor, OmniGlass.Ior, OmniGlass.RoughnessAmount, OmniPBR.AlbedoColor, OmniPBR.RoughnessAmount, OmniPBR.OpacityAmount, OmniPBR.OpacityOn, OmniPBR.MetallicAmount };

    // Emissive color/intensity are authored via addEmissiveColorToPbrMaterial (MDL + Preview Surface), not as raw MDL-only inputs.
    private static readonly List<string> emissiveKeys = new List<string>() { OmniPBR.EmissiveOn, OmniPBR.EmissiveColor, OmniPBR.EmissiveIntensity };

    public void Write(long stageId, string materialPath)
    {
        bool emissiveWritten = writeEmissive(stageId, materialPath);
        foreach (var kvp in Booleans)
        {
            if (alreadyWritten.Contains(kvp.Key) || (emissiveWritten && emissiveKeys.Contains(kvp.Key)))
            {
                continue;
            }
            usd.exporter.revit.core.createMdlShaderInputBool(stageId, materialPath, kvp.Key, kvp.Value);
        }
        foreach (var kvp in Integers)
        {
            usd.exporter.revit.core.createMdlShaderInputInt(stageId, materialPath, kvp.Key, kvp.Value);
        }
        foreach (var kvp in Floats)
        {
            if (alreadyWritten.Contains(kvp.Key) || (emissiveWritten && emissiveKeys.Contains(kvp.Key)))
            {
                continue;
            }
            usd.exporter.revit.core.createMdlShaderInputFloat(stageId, materialPath, kvp.Key, kvp.Value);
        }
        foreach (var kvp in GfVec2fs)
        {
            usd.exporter.revit.core.createMdlShaderInputFloat2(stageId, materialPath, kvp.Key, kvp.Value);
        }
        foreach (var kvp in GfVec3fs)
        {
            if (alreadyWritten.Contains(kvp.Key) || (emissiveWritten && emissiveKeys.Contains(kvp.Key)))
            {
                continue;
            }
            usd.exporter.revit.core.createMdlShaderInputColor3f(stageId, materialPath, kvp.Key, kvp.Value);
        }
        foreach (var kvp in Assets)
        {
            switch (kvp.Key)
            {
                case OmniPBR.AlbedoMap:
                    usd.exporter.revit.core.addDiffuseTextureToPbrMaterial(stageId, materialPath, kvp.Value);
                    break;
                case OmniPBR.NormalMap:
                    usd.exporter.revit.core.addNormalTextureToPbrMaterial(stageId, materialPath, kvp.Value);
                    break;
                case OmniPBR.OpacityMap:
                    usd.exporter.revit.core.addOpacityTextureToPbrMaterial(stageId, materialPath, kvp.Value);
                    break;
                case OmniPBR.RoughnessMap:
                    usd.exporter.revit.core.addRoughnessTextureToPbrMaterial(stageId, materialPath, kvp.Value);
                    break;
                case OmniPBR.MetallicMap:
                    usd.exporter.revit.core.addMetallicTextureToPbrMaterial(stageId, materialPath, kvp.Value);
                    break;
                case OmniPBR.OrmMap:
                    usd.exporter.revit.core.addOrmTextureToPbrMaterial(stageId, materialPath, kvp.Value);
                    break;
                case OmniGlass.GlassMap:
                    usd.exporter.revit.core.createMdlShaderInputAsset(stageId, materialPath, kvp.Key, kvp.Value, usd.exporter.revit.ColorSpace.eSrgb);
                    break;
                default:
                    usd.exporter.revit.core.createMdlShaderInputAsset(stageId, materialPath, kvp.Key, kvp.Value, usd.exporter.revit.ColorSpace.eRaw);
                    break;
            }
            // glass: the same map in the UsdPreviewSurface; opacity stays a value of its own
            if (previewGlassInputs.TryGetValue(kvp.Key, out string surfaceInput))
            {
                usd.exporter.revit.core.addPreviewSurfaceTexture(stageId, materialPath, previewTextures[kvp.Key], kvp.Value, kvp.Key == OmniGlass.NormalMap, surfaceInput);
            }
        }
        writePreviewTextures(stageId, materialPath);
    }

    // The transforms, tint and bump strength for the UsdPreviewSurface textures
    private void writePreviewTextures(long stageId, string materialPath)
    {
        foreach (KeyValuePair<string, SurfaceMap> pair in Transforms)
        {
            SurfaceMap map = pair.Value;
            bool identity = map.Scale.x == 1.0f && map.Scale.y == 1.0f && map.Translate.x == 0.0f && map.Translate.y == 0.0f && map.Rotate == 0.0f;
            if (!identity && previewTextures.TryGetValue(pair.Key, out string texture))
            {
                usd.exporter.revit.core.addTextureTransformToPreviewSurface(stageId, materialPath, texture, map.Scale, map.Rotate, map.Translate);
            }
        }
        if (Assets.ContainsKey(OmniPBR.AlbedoMap) && GfVec3fs.TryGetValue(OmniPBR.AlbedoTint, out usd.exporter.revit.GfVec3f tint))
        {
            usd.exporter.revit.core.scalePreviewTexture(stageId, materialPath, previewTextures[OmniPBR.AlbedoMap], new usd.exporter.revit.GfVec4f(tint.x, tint.y, tint.z, 1.0f));
        }
        if (Assets.ContainsKey(OmniPBR.NormalMap) && Floats.TryGetValue(OmniPBR.NormalAmount, out float amount))
        {
            usd.exporter.revit.core.scalePreviewTexture(stageId, materialPath, previewTextures[OmniPBR.NormalMap], new usd.exporter.revit.GfVec4f(amount, amount, 1.0f, 1.0f));
        }
        if (Assets.ContainsKey(OmniGlass.NormalMap) && Floats.TryGetValue(OmniGlass.NormalAmount, out float glassAmount))
        {
            usd.exporter.revit.core.scalePreviewTexture(stageId, materialPath, previewTextures[OmniGlass.NormalMap], new usd.exporter.revit.GfVec4f(glassAmount, glassAmount, 1.0f, 1.0f));
        }
    }

    // Authors the emissive color to both the OmniPBR MDL shader and the UsdPreviewSurface shader so self-illuminated
    // materials render in non-RTX/MDL viewers while keeping the same OmniPBR inputs for the RTX path.
    private bool writeEmissive(long stageId, string materialPath)
    {
        if (!Booleans.TryGetValue(OmniPBR.EmissiveOn, out bool emissiveOn) || !emissiveOn)
        {
            return false;
        }
        usd.exporter.revit.GfVec3f color = GfVec3fs.TryGetValue(OmniPBR.EmissiveColor, out usd.exporter.revit.GfVec3f emissiveColor) ? emissiveColor : new usd.exporter.revit.GfVec3f(1.0f, 1.0f, 1.0f);
        float intensity = Floats.TryGetValue(OmniPBR.EmissiveIntensity, out float emissiveIntensity) ? emissiveIntensity : 0.0f;
        return usd.exporter.revit.core.addEmissiveColorToPbrMaterial(stageId, materialPath, color, intensity);
    }
}

internal static class OmniPBR
{
    public const string Path = "OmniPBR.mdl";
    public const string Module = "OmniPBR";
    public const string AlbedoColor = "diffuse_color_constant";
    public const string AlbedoMap = "diffuse_texture";
    public const string AlbedoDesaturation = "albedo_desaturation";
    public const string AlbedoAdd = "albedo_add";
    public const string AlbedoBrightness = "albedo_brightness";
    public const string AlbedoTint = "diffuse_tint";
    public const string AoAmount = "ao_to_diffuse";
    public const string AoMap = "ao_texture";
    public const string EmissiveOn = "enable_emission";
    public const string EmissiveColor = "emissive_color";
    public const string EmissiveMaskMap = "emissive_mask_texture";
    public const string EmissiveIntensity = "emissive_intensity";
    public const string MetallicAmount = "metallic_constant";
    public const string MetallicMapInfluence = "metallic_texture_influence";
    public const string MetallicMap = "metallic_texture";
    public const string SpecularAmount = "specular_level";
    public const string OrmOn = "enable_ORM_texture";
    public const string OrmMap = "ORM_texture";
    public const string RoughnessAmount = "reflection_roughness_constant";
    public const string RoughnessMapInfluence = "reflection_roughness_texture_influence";
    public const string RoughnessMap = "reflectionroughness_texture";
    public const string NormalAmount = "bump_factor";
    public const string NormalMap = "normalmap_texture";
    public const string DetailNormalAmount = "detail_bump_factor";
    public const string DetailNormalMap = "detail_normalmap_texture";
    public const string OpacityOn = "enable_opacity";
    public const string OpacityTextureOn = "enable_opacity_texture";
    public const string OpacityAmount = "opacity_constant";
    public const string OpacityMap = "opacity_texture";
    public const string OpacityThreshold = "opacity_threshold";
    public const string UvwCoorindatesOn = "project_uvw";
    public const string WorldCoordinatesOn = "world_or_object";
    public const string UvIndex = "uv_space_index";
    public const string TextureTranslate = "texture_translate";
    public const string TextureScale = "texture_scale";
    public const string TextureRotation = "texture_rotate";
    public const string DetailTextureTranslate = "detail_texture_translate";
    public const string DetailTextureScale = "detail_texture_scale";
    public const string DetailTextureRotate = "detail_texture_rotate";

    public const float DefaultOpacity = 1.0f;
    public const float DefaultRoughness = 0.5f;
    public const float DefaultMetallic = 0.0f;
}

internal static class OmniGlass
{
    public const string Path = "OmniGlass.mdl";
    public const string Module = "OmniGlass";
    public const string GlassColor = "glass_color";
    public const string GlassMap = "glass_color_texture";
    public const string Absorbtion = "depth";
    public const string RoughnessAmount = "frosting_roughness";
    public const string RoughnessMapInfluence = "roughness_texture_influence";
    public const string RoughnessMap = "roughness_texture";
    public const string NormalMap = "normal_map_texture";
    public const string NormalAmount = "normal_map_strength";
    public const string Ior = "glass_ior";
    public const string OpacityAmount = "cutout_opacity";
    public const string ThinWalled = "thin_walled";
    public const string ReflectionMap = "reflection_color_texture";
    public const string ReflectionColor = "reflection_color";
    public const string UvwCoorindatesOn = "project_uvw";
    public const string WorldCoordinatesOn = "world_or_object";
    public const string UvIndex = "uv_space_index";
    public const string TextureTranslate = "texture_translate";
    public const string TextureScale = "texture_scale";
    public const string TextureRotation = "texture_rotate";

    public const float DefaultIor = 1.491f;
    public const float DefaultRoughness = 0.02f;
}
}
