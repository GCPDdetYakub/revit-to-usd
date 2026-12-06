// SPDX-FileCopyrightText: Copyright (c) 2023-2026 NVIDIA CORPORATION & AFFILIATES. All rights reserved.
// SPDX-License-Identifier: Apache-2.0
//
// Modified by GCPD, 2026: the message is passed as text, not as a printf format.
#include "logging.h"

#include "Log.h"

extern "C"
{
    USD_EXPORTER_REVIT_API void usd_exporter_revit_log_info(const char* message)
    {
        USD_EXPORTER_REVIT_LOG_INFO("%s", message);
    }

    USD_EXPORTER_REVIT_API void usd_exporter_revit_log_warning(const char* message)
    {
        USD_EXPORTER_REVIT_LOG_WARN("%s", message);
    }

    USD_EXPORTER_REVIT_API void usd_exporter_revit_log_error(const char* message)
    {
        USD_EXPORTER_REVIT_LOG_ERROR("%s", message);
    }
}
