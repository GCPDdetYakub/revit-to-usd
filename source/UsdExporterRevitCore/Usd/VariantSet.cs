// SPDX-FileCopyrightText: Copyright (c) 2023-2026 NVIDIA CORPORATION & AFFILIATES. All rights reserved.
// SPDX-License-Identifier: Apache-2.0
// Modified by GCPD, 2026: options are found by the shape of the geometry
//
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace UsdExporterRevitCore
{
internal class VariantSet : Prim
{
    // long is Revit Type Id
    public List<VariantOption> Options;

    public VariantSet(long stageId, string name, Prim parent) : base(stageId, name, parent)
    {
        PrimType = PrimType.VariantSet;
        Kind = PrimKind.None;
        Options = new List<VariantOption>();
    }

    public bool HasOption(long typeId, List<MeshData> meshData, out string optionName)
    {
        optionName = string.Empty;
        foreach (VariantOption option in Options)
        {
            if (option.RevitTypeId == typeId && MeshData.SameShape(meshData, ExportManager.GetStage(option.GeometryStageId).Default.Children.OfType<Mesh>().Select(m => m.MeshData).ToList()))
            {
                optionName = option.Name;
                return true;
            }
        }
        return false;
    }

    public override void Write(long stageId)
    {
        pxr.usd.variantSet.addSetToPrim(stageId, Parent.Path, Name);
        foreach (VariantOption option in Options)
        {
            option.Write(stageId);
        }
        base.Write(stageId);
    }
}

internal class VariantOption : Prim
{
    public List<MaterialOverride> MaterialBindings;
    public long GeometryStageId;
    public long RevitTypeId;

    public VariantOption(long stageId, long revitTypeId, string name, Prim parent) : base(stageId, name, parent)
    {
        MaterialBindings = new List<MaterialOverride>();
        RevitTypeId = revitTypeId;
    }
    public override void Write(long stageId)
    {
        pxr.usd.variantSet.addOptionToSet(stageId, Parent.Parent.Path, Parent.Name, Name);
        pxr.usd.stage.setVariantEditTarget(stageId, Parent.Parent.Path, Parent.Name, Name);

        Stage stage = ExportManager.GetStage(stageId);
        Prim instance = stage.GetPrimAtPath(stage.Default.Path + "/Instance");
        if (instance != null)
        {
            if (ExportManager.Settings.Options.FamilyInstanceStyle == FamilyInstancingStyle.ExternalAssetAsPayload)
            {
                pxr.usd.prim.addPayload(stageId, instance.Path, ReferencePath);
            }
            else
            {
                pxr.usd.prim.addReference(stageId, instance.Path, ReferencePath);
            }
        }

        foreach (MaterialOverride materialOverride in MaterialBindings)
        {
            usd.exporter.revit.core.bindMaterial(stageId, materialOverride.PrimPath, materialOverride.MaterialPath);
        }
        pxr.usd.stage.setEditTargetToRoot(stageId);
        base.Write(stageId);
    }
}
}
