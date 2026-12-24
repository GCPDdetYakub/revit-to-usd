# SPDX-FileCopyrightText: Copyright (c) 2026 GCPD
# SPDX-License-Identifier: Apache-2.0
#
# Load the OpenUSD of Revit and the Revit to USD core in one process, in a given order, and write a scene
# through the core. Shows whether the two OpenUSD copies get in each other's way (same file names).
#   python -I check_coexist.py <RevitToUsd folder> <Revit USD folder or -> <revit-first|core-first|core-only> <out.usda>
# Use the Python 3.12 of the build (_build\target-deps\python\python.exe). Revit's tbb12.dll is loaded first,
# as Revit does at start. Prints the loaded tbb12, python312 and *_tf.dll files and "RESULT OK" or "RESULT FAIL".
# With the NVIDIA OpenUSD (usd_ names) the second copy fails with error 127 (procedure not found).
import ctypes, os, sys
from ctypes import wintypes

core_dir, revit_dir, order, out = sys.argv[1:5]
# The pxr Python modules of the core: OpenUSD imports them when Python is running in the process.
sys.path.insert(0, os.path.join(core_dir, 'python'))
k32 = ctypes.WinDLL('kernel32', use_last_error=True)
k32.LoadLibraryExW.restype = wintypes.HMODULE
k32.LoadLibraryExW.argtypes = [wintypes.LPCWSTR, wintypes.HANDLE, wintypes.DWORD]
FLAGS = 0x00001000 | 0x00000100  # LOAD_LIBRARY_SEARCH_DEFAULT_DIRS | LOAD_LIBRARY_SEARCH_DLL_LOAD_DIR

def load(path):
    h = k32.LoadLibraryExW(path, None, FLAGS)
    if not h:
        return ctypes.get_last_error()
    return 0

# Revit libraries that its accelerated graphics needs (Hydra and usdImaging pull in the rest).
REVIT_LIBS = ['usd_tf.dll', 'usd_sdf.dll', 'usd_usd.dll', 'usd_usdGeom.dll', 'usd_hd.dll', 'usd_usdImaging.dll', 'usd_hdSt.dll']

def load_revit():
    bad = []
    for name in REVIT_LIBS:
        err = load(os.path.join(revit_dir, name))
        if err:
            bad.append(f'{name}: error {err}')
    print('revit OpenUSD:', 'loaded' if not bad else 'FAILED ' + '; '.join(bad))
    return not bad

def run_core():
    os.add_dll_directory(core_dir)
    err = load(os.path.join(core_dir, 'usd_exporter_revit.dll'))
    if err:
        print(f'core: FAILED to load, error {err}')
        return False
    core = ctypes.CDLL(os.path.join(core_dir, 'usd_exporter_revit.dll'))
    core.usd_exporter_revit_core_startup.restype = ctypes.c_bool
    core.usd_exporter_revit_core_createStage.restype = ctypes.c_longlong
    core.usd_exporter_revit_core_createStage.argtypes = [ctypes.c_char_p, ctypes.c_char_p, ctypes.c_char_p, ctypes.c_double]
    core.usd_exporter_revit_core_defineXform.argtypes = [ctypes.c_longlong, ctypes.c_char_p]
    core.usd_exporter_revit_core_defineXform.restype = ctypes.c_void_p
    core.usd_exporter_revit_core_saveStage.argtypes = [ctypes.c_longlong, ctypes.c_char_p]
    ok = core.usd_exporter_revit_core_startup()
    stage = core.usd_exporter_revit_core_createStage(out.encode(), b'World', b'Z', 0.001)
    core.usd_exporter_revit_core_defineXform(stage, b'/World/Building')
    core.usd_exporter_revit_core_defineXform(stage, b'/World/Building/Level_1')
    core.usd_exporter_revit_core_saveStage(stage, b'')
    written = os.path.exists(out) and os.path.getsize(out) > 0
    print(f'core: startup={ok}, stage={stage}, file written={written}')
    return written

def loaded_modules(filter_):
        # list loaded tbb / python DLLs of this process
    psapi = ctypes.WinDLL('psapi')
    k32.GetCurrentProcess.restype = wintypes.HANDLE
    psapi.EnumProcessModules.argtypes = [wintypes.HANDLE, ctypes.c_void_p, wintypes.DWORD, ctypes.POINTER(wintypes.DWORD)]
    psapi.GetModuleFileNameExW.argtypes = [wintypes.HANDLE, wintypes.HMODULE, wintypes.LPWSTR, wintypes.DWORD]
    hproc = k32.GetCurrentProcess()
    arr = (wintypes.HMODULE * 2048)()
    needed = wintypes.DWORD()
    psapi.EnumProcessModules(hproc, arr, ctypes.sizeof(arr), ctypes.byref(needed))
    names = []
    for i in range(needed.value // ctypes.sizeof(wintypes.HMODULE)):
        buf = ctypes.create_unicode_buffer(1024)
        psapi.GetModuleFileNameExW(hproc, arr[i], buf, 1024)
        if filter_(buf.value.lower()):
            names.append(buf.value)
    return names

if os.path.exists(out):
    os.remove(out)
results = []
if revit_dir != '-':
    # Revit loads its own tbb12.dll (Revit folder) at start, before any add-in.
    revit_root = os.path.dirname(os.path.abspath(revit_dir))
    os.add_dll_directory(revit_root)
    print('revit tbb12:', 'loaded' if not load(os.path.join(revit_root, 'tbb12.dll')) else 'FAILED')
if order == 'revit-first':
    results.append(load_revit()); results.append(run_core())
elif order == 'core-first':
    results.append(run_core()); results.append(load_revit())
else:
    results.append(run_core())
for m in loaded_modules(lambda n: 'tbb' in n or 'python3' in n or n.endswith('_tf.dll')):
    print('loaded:', m)
print('RESULT', 'OK' if all(results) else 'FAIL')
