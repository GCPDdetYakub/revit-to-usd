// SPDX-FileCopyrightText: Copyright (c) 2023-2026 NVIDIA CORPORATION & AFFILIATES. All rights reserved.
// SPDX-License-Identifier: Apache-2.0
// Modified by GCPD, 2026: the creator written by the plugin: its own name and release version
//

#include "LayerAlgo.h"

#include "Core.h"
#include "Log.h"
#include "SettingsState.h"

#include <pxr/usd/usd/stage.h>

using namespace pxr;

namespace usd::exporter::revit::core
{

static const std::string g_authoringKey = "creator";
// GCPD, 2026: name and version of the plugin given by the plugin itself; empty = the client name and version of the settings
static std::string g_creator;

bool hasLayerAuthoringMetadata(pxr::SdfLayerHandle layer)
{
    VtDictionary data = layer->GetCustomLayerData();
    return data.find(g_authoringKey) != data.end();
}

void setLayerAuthoringMetadata(pxr::SdfLayerHandle layer)
{
    if (!initialized())
    {
        USD_EXPORTER_REVIT_LOG_ERROR("`startup()` must succeed prior calling `setLayerAuthoringMetadata`");
        return;
    }

    const SettingsState& settings = settingsState();
    const std::string& appName = settings.appName;
    const std::string& appVersion = settings.appVersion;
    const std::string& clientName = settings.clientName;
    const std::string& clientVersion = settings.clientVersion;

    VtDictionary data = layer->GetCustomLayerData();
    data[g_authoringKey] = appName + " " + appVersion + " via " + (g_creator.empty() ? clientName + " " + clientVersion : g_creator);
    layer->SetCustomLayerData(data);
}

} // namespace usd::exporter::revit::core

extern "C"
{
    USD_EXPORTER_REVIT_API void usd_exporter_revit_core_setCreator(const char* creator)
    {
        usd::exporter::revit::core::g_creator = (creator == nullptr) ? std::string() : std::string(creator);
    }
}
