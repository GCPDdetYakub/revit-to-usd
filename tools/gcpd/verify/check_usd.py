# SPDX-FileCopyrightText: Copyright (c) 2026 GCPD
# SPDX-License-Identifier: Apache-2.0
#
# USD standard check of an exported file with usdchecker (OpenUSD validators) from the build dependencies.
#
#   python check_usd.py <file.usd[c]> [--usdchecker PATH] [--dlls DIR] [--keep]
#
# usdchecker.exe cannot open paths with non-ASCII characters, so the file is copied together with the
# neighbouring Looks.usd[c] and the Looks, Families, Links, IES and Drawings folders into a temporary ASCII folder (%TEMP%\rtu_check_<pid>),
# checked there and the folder is removed (--keep leaves it).
# Messages are split into:
#   expected  MDL shaders and modules (sourceType 'mdl' not in the Sdr registry, OmniPBR.mdl/OmniGlass.mdl
#             not resolvable without Omniverse) - not a problem of the file;
#   errors    everything else (e.g. MismatchedPropertyType on UsdPreviewSurface shaders, missing textures).
# Defaults: usdchecker from _build\target-deps\usd\release\bin; runtime DLLs (tbb, python) from the first
# _build\gcpd-plugins\<variant>\RevitToUsd folder.
# Exit code: 0 - no errors (expected messages only), 1 - errors, 2 - usage error.
# Works with any Python 3 (stdlib only), hython included.

import glob
import os
import re
import shutil
import subprocess
import sys
import tempfile

REPO = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", ".."))
EXPECTED = [
    r"ShaderSdrCompliance\.MissingSourceTypeInRegistry\).*sourceType 'mdl'",
    r"UnresolvableDependency\).*'Omni(PBR|Glass|Surface\w*)\.mdl'",
]


def opt(argv, name, default):
    return argv[argv.index(name) + 1] if name in argv else default


def main(argv):
    valued = ("--usdchecker", "--dlls")
    args = [a for i, a in enumerate(argv) if not a.startswith("--") and (i == 0 or argv[i - 1] not in valued)]
    if len(args) < 1 or not os.path.isfile(args[0]):
        print("usage: check_usd.py <file.usd[c]> [--usdchecker PATH] [--dlls DIR] [--keep]")
        return 2
    src = os.path.abspath(args[0])
    usd = opt(argv, "--usdchecker", os.path.join(REPO, "_build", "target-deps", "usd", "release", "bin", "usdchecker.exe"))
    dlls = opt(argv, "--dlls", None)
    if dlls is None:
        found = sorted(glob.glob(os.path.join(REPO, "_build", "gcpd-plugins", "*", "RevitToUsd")))
        dlls = found[0] if found else ""
    if not os.path.isfile(usd):
        print("usdchecker not found: %s (build the repo first or pass --usdchecker)" % usd)
        return 2

    work = os.path.join(tempfile.gettempdir(), "rtu_check_%d" % os.getpid())
    os.makedirs(work)
    try:
        folder = os.path.dirname(src)
        name = "model" + os.path.splitext(src)[1]
        shutil.copy2(src, os.path.join(work, name))
        for extra in ("Looks.usd", "Looks.usdc", "Looks.usda"):
            if os.path.isfile(os.path.join(folder, extra)):
                shutil.copy2(os.path.join(folder, extra), os.path.join(work, extra))
        for sub in ("Looks", "Families", "Links", "IES", "Drawings"):
            if os.path.isdir(os.path.join(folder, sub)):
                shutil.copytree(os.path.join(folder, sub), os.path.join(work, sub))

        env = dict(os.environ)
        lib = os.path.join(os.path.dirname(os.path.dirname(usd)), "lib")
        env["PATH"] = os.pathsep.join(p for p in (os.path.dirname(usd), lib, dlls, os.path.join(dlls, "python-runtime") if dlls else "", env.get("PATH", "")) if p)
        if dlls and os.path.isdir(os.path.join(dlls, "python-runtime")):
            env["PYTHONHOME"] = os.path.join(dlls, "python-runtime")
        # stdout and stderr separately: merged, warnings get spliced into the middle of error lines
        p = subprocess.run([usd, name], cwd=work, env=env, stdout=subprocess.PIPE, stderr=subprocess.PIPE)
        out = p.stdout.decode("utf-8", errors="replace").splitlines() + p.stderr.decode("utf-8", errors="replace").splitlines()
    finally:
        if "--keep" not in argv:
            shutil.rmtree(work, ignore_errors=True)
        else:
            print("kept: %s" % work)

    expected, errors = [], []
    for line in out:
        if not line.startswith("Error:"):
            continue
        (expected if any(re.search(x, line) for x in EXPECTED) else errors).append(line)
    print("file: %s" % src)
    print("usdchecker: %s (exit %d)" % (usd, p.returncode))
    print("\nexpected (MDL) messages: %d" % len(expected))
    kinds = {}
    for line in expected:
        k = re.sub(r"<[^>]*>", "<prim>", line)
        kinds[k] = kinds.get(k, 0) + 1
    for k in sorted(kinds):
        print("  %6d x %s" % (kinds[k], k))
    print("\nerrors: %d" % len(errors))
    for line in errors:
        print("  " + line)
    if p.returncode not in (0, 1) and not expected and not errors:
        print("\nusdchecker did not run correctly; output:")
        print("\n".join(out[-20:]))
        return 1
    return 1 if errors else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
