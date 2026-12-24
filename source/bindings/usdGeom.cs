// SPDX-FileCopyrightText: Copyright (c) 2023-2026 NVIDIA CORPORATION & AFFILIATES. All rights reserved.
// SPDX-License-Identifier: Apache-2.0
// Modified by GCPD, 2026: read UTF-8 strings from native core with stringutil.convertUTF8String; pass strings to native code as NUL-terminated UTF-8 (stringutil.toCString)
//

using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using usd.exporter.revit;

namespace pxr.usd.usdGeom
{
public class cylinder
{
    [DllImport("usd_exporter_revit", EntryPoint = "pxr_usd_defineCylinder", ExactSpelling = false, CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr pxr_usd_defineCylinder(long stage_id, byte[] parent, byte[] name, GfVec3f start, GfVec3f end, double radius);

    public static string define(long stage_id, string parent_path, string name, GfVec3f start, GfVec3f end, double radius)
    {
        IntPtr intPtr = pxr_usd_defineCylinder(stage_id, global::usd.exporter.revit.stringutil.toCString(parent_path), global::usd.exporter.revit.stringutil.toCString(name), start, end, radius);
        return global::usd.exporter.revit.stringutil.convertUTF8String(intPtr);
    }
}
public class scope
{
    [DllImport("usd_exporter_revit", EntryPoint = "pxr_usd_defineScope", ExactSpelling = false, CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr pxr_usd_defineScope(long stage_id, byte[] parent, byte[] name);

    public static string define(long stage_id, string parent_path, string name)
    {
        IntPtr intPtr = pxr_usd_defineScope(stage_id, global::usd.exporter.revit.stringutil.toCString(parent_path), global::usd.exporter.revit.stringutil.toCString(name));
        return global::usd.exporter.revit.stringutil.convertUTF8String(intPtr);
    }
}
}
