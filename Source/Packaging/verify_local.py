"""Run local checks only. No dependency restore, key access, upload or hosted job."""
import argparse
import os
from pathlib import Path
import subprocess
import sys
import tempfile
from zipfile import ZipFile

ROOT = Path(__file__).resolve().parents[2]
HERE = Path(__file__).resolve().parent


def run(*command, cwd=ROOT, **kwargs):
    print("> " + " ".join(map(str, command)), flush=True)
    return subprocess.run(command, check=True, cwd=cwd, **kwargs)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--linux-engine", action="store_true", help="Run portable FFmpeg and package tests")
    parser.add_argument("--windows", action="store_true", help="Build and test a Windows + browser candidate")
    parser.add_argument("--player", action="store_true", help="Use the verified cached WebView2 SDK")
    parser.add_argument("--upgrade", action="store_true", help="Build and verify a Windows upgrade without media tools")
    parser.add_argument("--browser-qa", action="store_true", help="Run offline Chrome QA during packaging")
    parser.add_argument("--android", action="store_true", help="Check an unsigned APK with cached dependencies")
    parser.add_argument("--require-16k", action="store_true", help="Fail if Android native libraries are incompatible")
    args = parser.parse_args()
    if (args.player or args.browser_qa or args.upgrade) and not args.windows:
        parser.error("--player, --upgrade and --browser-qa require --windows")
    if args.require_16k and not args.android:
        parser.error("--require-16k needs --android")
    if (args.android or args.windows) and os.name != "nt":
        parser.error("The Windows and Android scripts require a Windows host")

    py = (sys.executable, "-B")
    ps = ("powershell.exe", "-NoProfile", "-ExecutionPolicy", "Bypass", "-File")
    # A Python process started by PowerShell 7 can pass incompatible modules to
    # Windows PowerShell 5.1. Let the child discover its own built-in modules.
    ps_env = os.environ.copy()
    ps_env.pop("PSMODULEPATH", None)
    run(*py, "-m", "unittest", "discover", "-s", "Source/Packaging")
    run("node", "Source/Browser/tests/links.cjs")
    with tempfile.TemporaryDirectory(prefix="ripstream-manual-") as folder:
        manual = Path(folder) / "RipStream User Manual.html"
        run(*py, "Source/Manual/build.py", manual)
        if args.android:
            # A clean checkout contains only the editable guide. Build and
            # inspect both offline formats before packaging the verified pair.
            android = ROOT / "Source/Android"
            run("node", "Source/Manual/qa.cjs", manual, folder)
            page_check = ["-Require16K"] if args.require_16k else []
            run(*ps, "pack/Build.ps1", "-Python", sys.executable, "-Unsigned", "-Offline",
                "-ManualDir", folder, *page_check, cwd=android, env=ps_env)
            with ZipFile(android / "pack/RipStream-unsigned.apk") as apk:
                for name, src in (("index.html", manual), ("RipStream-User-Manual.pdf", Path(folder) / "proof.pdf")):
                    if apk.read("assets/manual/" + name) != src.read_bytes():
                        raise ValueError(f"APK manual differs from the verified copy: {name}")
    if args.linux_engine:
        env = os.environ.copy()
        if os.name == "nt":
            tools = ROOT / "Apps/Windows/tools"
            run(*py, "Source/Packaging/windows_kit.py", tools)
            env["PATH"] = str(tools) + os.pathsep + env["PATH"]
        run(*py, "-m", "unittest", "discover", "-s", "tests", cwd=ROOT / "Source/Linux", env=env)
    if args.windows:
        options = (["-Player"] if args.player else []) + (["-BrowserQA"] if args.browser_qa else [])
        if args.upgrade:
            options.append("-Upgrade")
        run(*ps, HERE / "prepare.ps1", "-Python", sys.executable, *options, env=ps_env)
    if args.android:
        run(*ps, "check/library.ps1", "-Offline", cwd=android, env=ps_env)
        run(*ps, "check/check.ps1", cwd=android, env=ps_env)
        if args.require_16k:
            run(Path(os.environ["JAVA_HOME"]) / "bin/java.exe", "pack/NativePages.java",
                "pack/RipStream-unsigned.apk", cwd=android)
        else:
            print("Android development verification only. Run --require-16k before distribution.")
    print("Requested local checks completed. No publication.")


if __name__ == "__main__":
    main()
