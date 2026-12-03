// SPDX-FileCopyrightText: Copyright (c) 2023-2026 NVIDIA CORPORATION & AFFILIATES. All rights reserved.
// SPDX-License-Identifier: Apache-2.0
// Modified by GCPD, 2026: short and slightly sloped cylinders
//

#include "UsdGeom.h"

#include "StageCache.h"
#include "Types.h"
#include "XformAlgo.h"

#include <pxr/base/gf/matrix4d.h>
#include <pxr/base/gf/rotation.h>
#include <pxr/usd/usdGeom/cylinder.h>
#include <pxr/usd/usdGeom/metrics.h>
#include <pxr/usd/usdGeom/scope.h>

extern "C"
{
    USD_EXPORTER_REVIT_API const char* pxr_usd_defineCylinder(const long stage_id, const char* parent_path, const char* name, const pxr::GfVec3f start, const pxr::GfVec3f end, const double radius)
    {
        pxr::UsdStagePtr stage = usd::exporter::revit::core::stageCache.findStageFromId(stage_id);
        if (stage == nullptr)
        {
            return nullptr;
        }

        pxr::UsdPrim parentPrim = stage->GetPrimAtPath(pxr::SdfPath(parent_path));
        if (!parentPrim)
        {
            return nullptr;
        }

        pxr::SdfPath cylinderPath = parentPrim.GetPath().AppendChild(pxr::TfToken(name));
        pxr::UsdGeomCylinder cylinder = pxr::UsdGeomCylinder::Define(stage, cylinderPath);
        const std::string newPath = cylinder.GetPath().GetAsString();
        pxr::UsdPrim prim = cylinder.GetPrim();

        if (prim)
        {
            const pxr::GfVec3d axis = pxr::GfVec3d(end) - pxr::GfVec3d(start);

            // length of the line or "height" of the cylinder
            const double height = axis.GetLength();

            cylinder.CreateHeightAttr(pxr::VtValue(height));
            cylinder.CreateRadiusAttr(pxr::VtValue(radius));

            // the default axis of the cylinder is Z: rotate it to the line and move it to the midpoint
            pxr::GfMatrix4d matrix(1.0);
            if (height > 0.0)
            {
                matrix.SetRotate(pxr::GfRotation(pxr::GfVec3d::ZAxis(), axis));
            }
            matrix.SetTranslateOnly((pxr::GfVec3d(start) + pxr::GfVec3d(end)) * 0.5);

            if (usd::exporter::revit::core::setLocalTransform(prim, matrix))
            {
                pxr::VtVec3fArray extent;
                cylinder.ComputeExtent(height, radius, pxr::UsdGeomTokens->z, &extent);
                cylinder.CreateExtentAttr(pxr::VtValue(extent));
                std::string& buff = usd::exporter::revit::core::stageCache.getTempData(stage_id, newPath);
                return buff.c_str();
            }
        }
        return nullptr;
    }

    USD_EXPORTER_REVIT_API const char* pxr_usd_defineScope(const long int stage_id, const char* parent_path, const char* name)
    {
        pxr::UsdStagePtr stage = usd::exporter::revit::core::stageCache.findStageFromId(stage_id);
        if (stage == nullptr)
        {
            return nullptr;
        }

        pxr::UsdPrim parentPrim = stage->GetPrimAtPath(pxr::SdfPath(parent_path));
        if (!parentPrim)
        {
            return nullptr;
        }

        pxr::SdfPath scopePath = parentPrim.GetPath().AppendChild(pxr::TfToken(name));
        pxr::UsdGeomScope scope = pxr::UsdGeomScope::Define(stage, scopePath);
        const std::string newPath = scope.GetPath().GetAsString();

        std::string& buff = usd::exporter::revit::core::stageCache.getTempData(stage_id, newPath);

        return buff.c_str();
    }
}
