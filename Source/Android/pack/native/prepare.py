"""Prepare only the verified ARM64 runtimes. Never run a downloaded executable on the host."""
from pathlib import Path, PurePosixPath
import argparse
import hashlib
import shutil
import stat
import subprocess
import tarfile
import tempfile
from zipfile import ZipFile, ZipInfo, ZIP_DEFLATED

HERE = Path(__file__).resolve().parent
REVISION = "ba0ca5e71bdfc5664311aeb0df11a9e70f7c53c2"
BASE = ("https://raw.githubusercontent.com/hussain-najeb/youtubedl-android-next/"
        + REVISION + "/natives/src/main/jniLibs/arm64-v8a/")
FILES = {
    "libffmpeg.so": "f3fd5545bef8afdad5b702c8a678f1f9d02c73d8348eb344153384c1779d5b11",
    "libffmpeg.tar.xz.so": "55aafff3daf5c40fb2abc14f49e34b768e63d67907c37e543d67cfdb89924f03",
    "libffprobe.so": "29b2f959f82d170ae9bba43a208a5d65b8fd5c03e3d7f0fb549de183194ee06c",
    "libpython.so": "3bb14754d30d7ba58b2ab90d7b39799371cf308c493efd80c0f20a105698e055",
    "libpython.tar.xz.so": "40443d45366a74414138d1269e080c3f56886558d3cc8bb934a1f6a49398b853",
    "libqjs-cli.so": "deb12e616f70be291516c54ae5a174d40389047ef7b5bcccfc5cb304d2d65b8d",
}


def digest(path):
    with path.open("rb") as f:
        return hashlib.file_digest(f, "sha256").hexdigest()


def verified(cache, name, offline):
    target = cache / name
    if not target.exists():
        if offline:
            raise FileNotFoundError("Missing cached ARM64 file " + name)
        with tempfile.TemporaryDirectory(dir=cache) as tmp:
            download = Path(tmp) / name
            subprocess.run(["curl.exe", "--disable", "--fail", "--silent", "--show-error",
                            "--location", "--retry", "2", "--proto", "=https", "--proto-redir",
                            "=https", "--max-time", "180", "--output", download, BASE + name], check=True)
            if digest(download) != FILES[name]:
                raise ValueError("Unexpected upstream content for " + name)
            download.rename(target)
    if digest(target) != FILES[name]:
        raise ValueError("Cache mismatch for " + name)
    return target


def convert(source, destination, python):
    # The wrapper extracts ZIPs to app-private storage and follows Unix link modes.
    # Keep the same bytes as upstream for each retained executable and library.
    files = {}
    with tarfile.open(source, "r:xz") as tar:
        for entry in tar:
            name = entry.name
            path = PurePosixPath(name)
            if path.parts[:1] != ("usr",) or ".." in path.parts or "\\" in name or name != str(path):
                raise ValueError("Unexpected runtime path " + name)
            if entry.isdir():
                continue
            if "site-packages" in path.parts:
                package = path.parts[path.parts.index("site-packages") + 1]
                if package.startswith(("curl_cffi", "cffi", "_cffi_backend")) or package in {"bin", "share"}:
                    continue
            if name in files:
                raise ValueError("Duplicate " + name)
            if entry.issym() and PurePosixPath(entry.linkname).name == entry.linkname:
                files[name] = (stat.S_IFLNK | 0o777, entry.linkname.encode("ascii"))
            elif entry.isfile():
                files[name] = (stat.S_IFREG | 0o644, tar.extractfile(entry).read())
            else:
                raise ValueError("Unsupported entry " + name)
    if python:
        # The wrapper sets SSL_CERT_FILE to this legacy location.
        files["usr/etc/tls/cert.pem"] = files["usr/lib/python3.14/site-packages/certifi/cacert.pem"]
    with ZipFile(destination, "x") as archive:
        for name, (mode, data) in sorted(files.items()):
            if stat.S_ISLNK(mode):
                target = str(PurePosixPath(name).parent / data.decode("ascii"))
                if target not in files or not stat.S_ISREG(files[target][0]):
                    raise ValueError("Bad link " + name)
            info = ZipInfo(name)
            info.create_system = 3
            info.external_attr = mode << 16
            archive.writestr(info, data, ZIP_DEFLATED, compresslevel=6)
    with ZipFile(destination) as archive:
        if archive.testzip() or any(archive.read(k) != v[1] for k, v in files.items()):
            raise ValueError("Archive validation failed")
    if destination.stat().st_size in {14305904, 35608095, 35624931}:
        raise ValueError("Size would prevent native runtime refresh on upgrade")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("output", type=Path)
    parser.add_argument("--offline", action="store_true")
    parser.add_argument("--cache", type=Path, default=HERE.parent / "deps" / "native-1.5.0")
    args = parser.parse_args()
    args.cache.mkdir(parents=True, exist_ok=True)
    inputs = {n: verified(args.cache, n, args.offline) for n in FILES}
    args.output.mkdir(parents=True, exist_ok=False)
    for name, src in inputs.items():
        dest = args.output / name.replace(".tar.xz.", ".zip.").replace("qjs-cli", "qjs")
        if ".tar.xz." in name:
            convert(src, dest, name.startswith("libpython"))
        else:
            shutil.copyfile(src, dest)
        print(digest(dest), dest.name)


if __name__ == "__main__":
    main()
