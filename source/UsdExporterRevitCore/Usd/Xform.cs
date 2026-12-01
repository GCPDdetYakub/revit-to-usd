// SPDX-FileCopyrightText: Copyright (c) 2023-2026 NVIDIA CORPORATION & AFFILIATES. All rights reserved.
// SPDX-License-Identifier: Apache-2.0
// Modified by GCPD, 2026: BIM parameter values keep double quotes (were replaced with "in"); full precision of numeric values; parameters with the same name are kept; empty element reference written as Revit shows it
//
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Autodesk.Revit.DB;

namespace UsdExporterRevitCore
{
internal class Xform : Prim
{
    private double[,] matrix;
    private usd.exporter.revit.GfVec3d pivot = new usd.exporter.revit.GfVec3d(0.0, 0.0, 0.0);
    private List<BIMdata> bimData;
    public Xform(long stageId, string name, PrimKind kind, Prim parent = null) : base(stageId, name, parent)
    {
        Kind = kind;
        PrimType = PrimType.Xform;
        bimData = new List<BIMdata>();
    }
    public override void Write(long stageId)
    {
        if (Children.Count > 0 || !string.IsNullOrEmpty(ReferencePath) || bimData.Count > 0)
        {
            bool exists = false;
            if (!exists)
            {
                usd.exporter.revit.core.defineXform(stageId, Path);
            }
            if (matrix != null)
            {
                usd.exporter.revit.core.setLocalTransformPivot(stageId, Path, matrix, pivot);
            }
            if (bimData.Count > 0)
            {
                foreach (BIMdata param in bimData)
                {
                    string valid = usd.exporter.revit.core.getValidPrimName(stageId, param.Name);
                    pxr.usd.prim.createStringAttribute(stageId, Path, param.NameSpace + valid, param.Value);
                    if (param.Name != valid)
                    {
                        pxr.usd.prim.setAttributeDisplayName(stageId, Path, param.NameSpace + valid, param.Name);
                    }
                }
            }

            base.Write(stageId);

            foreach (Prim child in Children)
            {
                if (child is Scope)
                {
                    Scope scope = (Scope)child;
                    scope.Write(stageId);
                }
                if (child is Xform)
                {
                    Xform xform = (Xform)child;
                    xform.Write(stageId);
                }
                if (child is Light)
                {
                    Light light = (Light)child;
                    light.Write(stageId);
                }
            }
        }
    }
    public void SetTransform(Transform t)
    {
        matrix = new double[4, 4] { { t.BasisX.X, t.BasisX.Y, t.BasisX.Z, 0.0 }, { t.BasisY.X, t.BasisY.Y, t.BasisY.Z, 0.0 }, { t.BasisZ.X, t.BasisZ.Y, t.BasisZ.Z, 0.0 }, { t.Origin.X, t.Origin.Y, t.Origin.Z, 1.0 } };
    }

    public void SetPivot(XYZ point)
    {
        pivot = new usd.exporter.revit.GfVec3d(point.X, point.Y, point.Z);
    }

    public void AddBIMData(Element e)
    {
        string instance = "BIM:Instance:";
        string type = "BIM:Type:";

        if (e.Document.IsWorkshared)
        {
            WorksetTable table = e.Document.GetWorksetTable();
            addProperty(instance, "Workset", table.GetWorkset(e.WorksetId).Name);
        }
        addProperty(instance, "ElementId", e.Id.GetValue().ToString());
        addProperty(instance, "Category", e.Category.Name);
        foreach (Parameter p in e.GetOrderedParameters())
        {
            Tuple<string, string> prop = getProperty(p, e);
            addProperty(instance, prop.Item1, prop.Item2);
        }
        ElementId typeId = e.GetTypeId();
        if (typeId.GetValue() != ElementId.InvalidElementId.GetValue())
        {
            Element t = e.Document.GetElement(typeId);
            addProperty(type, "Name", t.Name);
            foreach (Parameter p in t.GetOrderedParameters())
            {
                Tuple<string, string> prop = getProperty(p, t);
                addProperty(type, prop.Item1, prop.Item2);
            }
        }
    }
    public void AddBIMProperty(string nameSpace, string key, string value)
    {
        addProperty(nameSpace, key, value);
    }
    private static Tuple<string, string> getProperty(Parameter p, Element e)
    {
        string none = "None";
        string key = p.Definition.Name;
        string value = string.Empty;
        if (p.StorageType == StorageType.ElementId)
        {
            if (p.HasValue)
            {
                try
                {
                    Element pe = e.Document.GetElement(p.AsElementId());
                    if (pe != null)
                    {
                        value = pe.Name;
                    }
                    else
                    {
                        // No element (e.g. "Phase Demolished" not set): the text Revit shows ("None" / "Нет"), empty if none
                        value = p.AsValueString() ?? string.Empty;
                    }
                }
                catch (Exception ex)
                {
                    usd.exporter.revit.log.info(ex.Message);
                    value = none;
                }
            }
        }
        else if (p.StorageType == StorageType.Double && p.HasValue)
        {
            value = fullPrecisionValueString(p, e) ?? p.AsValueString();
        }
        else
        {
            value = p.AsValueString();
        }
        return new Tuple<string, string>(key, value);
    }
    // AsValueString() rounds to the display accuracy of the project units (area 9.578 m2 -> "9,58").
    // Same project units, symbol and decimal separator, but up to 6 decimals without trailing zeros.
    // Returns null when the units do not allow it (e.g. feet and fractional inches): then the project format is used.
    private static string fullPrecisionValueString(Parameter p, Element e)
    {
        const double accuracy = 0.000001;
        try
        {
#if REV2021
            ForgeTypeId spec = p.Definition.GetSpecTypeId();
#else
            ForgeTypeId spec = p.Definition.GetDataType();
#endif
            FormatOptions options = new FormatOptions(e.Document.GetUnits().GetFormatOptions(spec));
            if (!options.IsValidAccuracy(accuracy))
            {
                return null;
            }
            options.Accuracy = accuracy;
            if (options.CanSuppressTrailingZeros())
            {
                options.SuppressTrailingZeros = true;
            }
            return p.AsValueString(options);
        }
        catch (Exception)
        {
            return null; // not a measurable spec (e.g. number, integer-like) or invalid options
        }
    }
    private void addProperty(string nameSpace, string key, string value)
    {
        if (value == null)
        {
            value = string.Empty;
        }
        // Quotes are kept as is: the value is written through the USD API, which escapes it in .usda
        // Two parameters with the same name (e.g. a shared and a family parameter) would be written to the same
        // attribute and the first value lost: the second one gets " (2)", the third " (3)", ...
        string unique = key;
        for (int n = 2; bimData.Exists(d => d.NameSpace == nameSpace && d.Name == unique); n++)
        {
            unique = key + " (" + n + ")";
        }
        bimData.Add(new BIMdata(nameSpace, unique, value));
    }
}

internal class BIMdata
{
    public string NameSpace;
    public string Name;
    public string Value;

    public BIMdata(string nameSpace, string name, string value)
    {
        NameSpace = nameSpace;
        Name = name;
        Value = value;
    }
}
}
