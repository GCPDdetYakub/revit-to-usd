// SPDX-FileCopyrightText: Copyright (c) 2023-2026 NVIDIA CORPORATION & AFFILIATES. All rights reserved.
// SPDX-License-Identifier: Apache-2.0
// Modified by GCPD, 2026: links by the Revit API instead of the parts of their names, nested links at any depth, a folder for every instance; nested links through their instances in the main model; links in the chosen coordinate system
//
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using Autodesk.Revit.DB;

namespace UsdExporterRevitCore
{
internal class Link
{
    public long LinkId;
    public long StageId;
    public Xform Prim;
    public Transform Transform;

    public Link(long linkId, long stageId)
    {
        LinkId = linkId;
        StageId = stageId;
    }

    // Links of the main model. Revit shows a nested link through its own instance in the main model,
    // placed in the coordinates of the main model, so nested links are links of the main model too.
    public static void SetUpLinks(List<RevitLinkInstance> links)
    {
        foreach (RevitLinkInstance link in links)
        {
            GetOrCreate(ExportManager.MainStage, link);
        }
    }

    // The link of an instance placed in the model of the stage (the main model or another link); null when it is not loaded.
    public static Link GetOrCreate(Stage parent, RevitLinkInstance instance)
    {
        long linkId = instance.Id.GetValue();
        if (parent.Links.TryGetValue(linkId, out Link link))
        {
            return link;
        }
        Document document = instance.GetLinkDocument();
        if (document == null)
        {
            usd.exporter.revit.log.warning($"Link \"{instance.Name}\" ({linkId}) is not loaded, it is not exported");
            return null;
        }

        string name = removeExtension(document.Title);
        string indexedName = name + "_" + getIndex(instance);
        string folderName = indexedName.RemoveBadWindowsFilePathChars();
        // every instance of a link has its own folder: the names of Looks and Families are fixed
        if (parent.Links.Values.Any(l => ExportManager.GetStage(l.StageId).Name.Equals(folderName, StringComparison.OrdinalIgnoreCase)))
        {
            folderName += "_" + linkId;
        }
        string folderPath = parent.FolderPath + "/Links/" + folderName;

        Stage stage = new Stage(folderPath, folderName, ExportManager.OutputExtension, name, true);
        stage.MaterialStageId = ExportManager.CreateMaterialStage(stage).Id;
        link = new Link(linkId, stage.Id);
        parent.Links.Add(linkId, link);

        // links are placed like the geometry: in the coordinate system chosen for the export
        Prim root = ExportManager.GetGeometryRoot(parent);
        Prim category = root.GetChild("RVT Links") ?? new Scope(parent.Id, "RVT Links", root);
        link.Prim = new Xform(parent.Id, indexedName, PrimKind.Component, category);
        link.Prim.AddStageReference(stage.Id, true);
        ExportManager.AddElement(parent.Id, linkId, link.Prim);
        MaterialManager.ProcessMaterials(document, ExportManager.GetStage(stage.MaterialStageId).Default);
        return link;
    }

    private static string removeExtension(string name)
    {
        return name.EndsWith(".rvt", StringComparison.OrdinalIgnoreCase) ? name.Substring(0, name.Length - 4) : name;
    }

    // The name of an instance is "<name of the type> : <number> : <location>".
    private static string getIndex(RevitLinkInstance instance)
    {
        string typeName = instance.Document.GetElement(instance.GetTypeId())?.Name ?? string.Empty;
        string rest = instance.Name.StartsWith(typeName, StringComparison.Ordinal) ? instance.Name.Substring(typeName.Length) : instance.Name;
        string index = rest.Trim(' ', ':').Split(':')[0].Trim();
        return int.TryParse(index, out _) ? index : instance.Id.GetValue().ToString();
    }
}
}
