"""仅在 Design/.cache 内安装工具；随仓库交付的二进制读取核心单独校验。"""
import hashlib
import json
import os
import platform
import shutil
import subprocess
import sys
import tempfile
import urllib.request
import zipfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
CACHE = ROOT / ".cache"
LOCK = json.loads((ROOT / "Tools/toolchain.lock.json").read_text("utf-8"))


def digest(path, algorithm="sha256"):
    result = hashlib.new(algorithm)
    with path.open("rb") as stream:
        for block in iter(lambda: stream.read(1024 * 1024), b""):
            result.update(block)
    return result.hexdigest()


def download(url, path, expected, algorithm="sha256"):
    print(f"下载并校验 {path.name}", file=sys.stderr)
    with urllib.request.urlopen(url, timeout=120) as response, path.open("wb") as dest:
        shutil.copyfileobj(response, dest)
    if digest(path, algorithm) != expected:
        raise ValueError(f"{path.name} 校验失败，未解压")


def extract_luban(archive, dest):
    dest.mkdir()
    for tool in ("7z", "7zz", "7zr"):
        if shutil.which(tool):
            subprocess.run([tool, "x", archive, "-y"], cwd=dest, check=True,
                           stdout=subprocess.DEVNULL)
            return
    if shutil.which("bsdtar") or os.name == "nt":
        subprocess.run([shutil.which("bsdtar") or "tar", "-xf", archive],
                       cwd=dest, check=True)
        return
    # Debian/Ubuntu 常只有 libarchive.so。直接加载锁定的纯 Python wheel，不修改全局环境。
    wheel = archive.parent / "libarchive.whl"
    download(LOCK["libarchive"]["url"], wheel, LOCK["libarchive"]["sha256"])
    subprocess.run([sys.executable, "-c",
                    "import sys;sys.path.insert(0,sys.argv[1]);"
                    "import libarchive;libarchive.extract_file(sys.argv[2])",
                    wheel, archive], cwd=dest, check=True)


def setup():
    for name, expected in LOCK["runtime"]["sha256"].items():
        if digest(ROOT / "Tools/Luban.Runtime" / name) != expected:
            raise ValueError(f"Runtime 文件与工具锁不一致：{name}")

    os_name = {"Darwin": "osx", "Linux": "linux", "Windows": "win"}.get(platform.system())
    machine = platform.machine().lower()
    arch = {"amd64": "x64", "x86_64": "x64", "aarch64": "arm64"}.get(machine, machine)
    rid = f"{os_name}-{arch}"
    sdk = LOCK["sdk"]["version"]
    version = LOCK["luban"]["version"]
    if rid not in LOCK["sdk"]["sha512"]:
        raise ValueError(f"未锁定该平台的 .NET SDK：{rid}")
    sdk_root = CACHE / f"dotnet-{sdk}-{rid}"
    tool_root = CACHE / f"luban-{version}-{LOCK['luban']['sha256'][:12]}"
    CACHE.mkdir(exist_ok=True)
    with tempfile.TemporaryDirectory(dir=CACHE) as tmp:
        stage = Path(tmp)
        if not sdk_root.exists():
            ext = "zip" if os_name == "win" else "tar.gz"
            pkg = stage / f"dotnet-sdk-{sdk}-{rid}.{ext}"
            download(f"https://builds.dotnet.microsoft.com/dotnet/Sdk/{sdk}/{pkg.name}",
                     pkg, LOCK["sdk"]["sha512"][rid], "sha512")
            unpacked = stage / "sdk"
            unpacked.mkdir()
            if ext == "zip":
                with zipfile.ZipFile(pkg) as archive:
                    archive.extractall(unpacked)
            else:
                subprocess.run(["tar", "-xzf", pkg, "-C", unpacked], check=True)
            unpacked.rename(sdk_root)
        if not tool_root.exists():
            pkg = stage / "Luban.7z"
            download(f"https://github.com/focus-creative-games/luban/releases/download/v{version}/Luban.7z",
                     pkg, LOCK["luban"]["sha256"])
            extract_luban(pkg, stage / "tool")
            (stage / "tool/Luban").rename(tool_root)

    os.environ.update(DOTNET_ROOT=str(sdk_root), DOTNET_CLI_HOME=str(CACHE / "home"),
                      DOTNET_NOLOGO="1", DOTNET_CLI_TELEMETRY_OPTOUT="1",
                      DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE="1")
    dotnet = sdk_root / ("dotnet.exe" if os.name == "nt" else "dotnet")
    dll = tool_root / "Luban.dll"
    actual = subprocess.check_output([dotnet, "--version"], cwd=ROOT, text=True).strip()
    config = json.loads(dll.with_suffix(".runtimeconfig.json").read_text("utf-8"))
    if (actual != sdk or digest(dll) != LOCK["luban"]["dllSha256"]
            or config["runtimeOptions"]["tfm"] != "net10.0"):
        raise ValueError("缓存与工具锁不符，请移走 .cache 后重新执行 setup")
    print(f"{rid}: SDK {actual}, Luban {version}, Runtime {LOCK['runtime']['version']}",
          file=sys.stderr)
    return dotnet, dll
