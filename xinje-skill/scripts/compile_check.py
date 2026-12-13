#!/usr/bin/env python3
"""
Headless XDPPro 3.8.1a official compiler verification wrapper for classic LAD XDP projects.
Compiles xdp_compile_check.cs (if needed), links models/AccData read-only via junction in a
local cache dir, and runs XDPPro's official Compile.dll (EditNode + CheckAllRules + LadToInst).
"""
import argparse
import os
import subprocess
import sys

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
CS_PATH = os.path.join(SCRIPT_DIR, "xdp_compile_check.cs")
CACHE_DIR = os.path.join(SCRIPT_DIR, ".compile_cache")
EXE_PATH = os.path.join(CACHE_DIR, "xdp_compile_check.exe")
DEFAULT_XDP_DIR = r"D:\XINJE\XDPPro\3.8.1a_20260422"
CSC_PATH = r"C:\Windows\Microsoft.NET\Framework\v4.0.30319\csc.exe"


def ensure_env(xdp_dir: str):
    os.makedirs(CACHE_DIR, exist_ok=True)
    # Only junction read-only models/; keep AccData local to .compile_cache so we NEVER mutate XDPPro's AccData!
    models_link = os.path.join(CACHE_DIR, "models")
    if not os.path.exists(models_link):
        subprocess.run(
            ["cmd", "/c", "mklink", "/J", models_link, os.path.join(xdp_dir, "models")],
            check=True,
            stdout=subprocess.DEVNULL,
            stderr=subprocess.DEVNULL,
        )
    os.makedirs(os.path.join(CACHE_DIR, "AccData"), exist_ok=True)

    need_build = (not os.path.exists(EXE_PATH)) or (
        os.path.getmtime(CS_PATH) > os.path.getmtime(EXE_PATH)
    )
    if need_build:
        cmd = [
            CSC_PATH,
            "/nologo",
            "/platform:x86",
            f"/r:{os.path.join(xdp_dir, 'Compile.dll')}",
            f"/r:{os.path.join(xdp_dir, 'Support.dll')}",
            "/r:System.Drawing.dll",
            "/r:System.IO.Compression.dll",
            "/r:System.IO.Compression.FileSystem.dll",
            "/r:System.Xml.dll",
            f"/out:{EXE_PATH}",
            CS_PATH,
        ]
        res = subprocess.run(cmd, capture_output=True, text=True)
        if res.returncode != 0:
            print("Failed to build xdp_compile_check.exe:", res.stdout, res.stderr, file=sys.stderr)
            sys.exit(2)


def main():
    parser = argparse.ArgumentParser(description="Run official XDPPro Compile.dll verification on an XDP file.")
    parser.add_argument("xdp", help="Path to target .xdp project file")
    parser.add_argument("--xdp-dir", default=DEFAULT_XDP_DIR, help="Path to XDPPro installation directory")
    args = parser.parse_args()

    ensure_env(args.xdp_dir)
    res = subprocess.run([EXE_PATH, os.path.abspath(args.xdp), args.xdp_dir])
    sys.exit(res.returncode)


if __name__ == "__main__":
    main()
