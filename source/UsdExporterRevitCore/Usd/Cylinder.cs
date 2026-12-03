// SPDX-FileCopyrightText: Copyright (c) 2023-2026 NVIDIA CORPORATION & AFFILIATES. All rights reserved.
// SPDX-License-Identifier: Apache-2.0
// Modified by GCPD, 2026: material of cylinders in links; material binding shared with Mesh
//
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace UsdExporterRevitCore
{
internal class Cylinder : Prim
{
    public usd.exporter.revit.GfVec3f StartPoint;
    public usd.exporter.revit.GfVec3f EndPoint;
    public double Radius;
    public long MaterialId;

    public Cylinder(long stageId, string name, Prim parent, usd.exporter.revit.GfVec3f startPoint, usd.exporter.revit.GfVec3f endPoint, double radius) : base(stageId, name, parent)
    {
        PrimType = PrimType.Cylinder;
        StartPoint = startPoint;
        EndPoint = endPoint;
        Radius = radius;
        ActivateBranch();
    }
    public override void Write(long stageId)
    {
        bool exists = false;
        pxr.usd.usdGeom.cylinder.define(stageId, Parent.Path, Name, StartPoint, EndPoint, Radius);
        if (exists)
        {
            pxr.usd.prim.setPrimToOver(stageId, Path);
        }
        MaterialManager.BindMaterial(stageId, Path, MaterialId);
        base.Write(stageId);
    }
}
}
