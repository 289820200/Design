"""Design 客户端配置：严格 JSON 检查 → Luban → C# 回读 → 可选发布到本仓。"""
import argparse
import json
import shutil
import subprocess
import sys
import tempfile
from pathlib import Path

from toolchain import ROOT, digest, setup

OUTPUT = ROOT / ".out"
VALIDATE = ("-f", "-x", "outputSaver=null")


def unique_object(pairs):
    obj = {}
    for key, value in pairs:
        if key in obj:
            raise ValueError(f"重复 JSON 键：{key}")
        obj[key] = value
    return obj


def check_rows(source, schema):
    # 首版只接受已支持的 XML map + JSON 数组，类型扩展时显式补校验。
    if schema["version"] != 2 or schema["target"] != "client":
        raise ValueError("未知的 Luban schema 格式或目标")
    beans = {bean["fullName"]: bean for bean in schema["beans"]}
    expected = set()
    for table in schema["tables"]:
        inputs = table["inputFiles"]
        if table["mode"] != "map" or len(inputs) != 1 or not inputs[0].startswith("*@"):
            raise ValueError(f"暂不支持该输入模式：{inputs}")
        path = Path(inputs[0][2:])
        if path.is_absolute() or ".." in path.parts or path.suffix != ".json":
            raise ValueError(f"非法源表路径：{path}")
        expected.add(path)
        fields = {field["name"]: field["type"].split("#")[0]
                  for field in beans[table["valueType"]]["fields"]}
        rows = json.loads((source / "Datas" / path).read_text("utf-8"),
                          object_pairs_hook=unique_object)
        if not isinstance(rows, list) or not rows:
            raise ValueError(f"{path} 必须是非空 JSON 数组")
        for index, row in enumerate(rows):
            where = f"{path}[{index}]"
            if not isinstance(row, dict) or row.keys() != fields.keys():
                raise ValueError(f"{where} 字段不符，应有 {list(fields)}，实际为 "
                                 f"{list(row) if isinstance(row, dict) else type(row).__name__}")
            for key, kind in fields.items():
                value = row[key]
                if kind == "int" and type(value) is int and -(2**31) <= value < 2**31:
                    continue
                if kind == "string" and isinstance(value, str) and value.strip():
                    continue
                raise ValueError(f"{where}.{key} 需要受支持的类型 {kind} 且不能为空")
            if type(row[table["index"]]) is not int or row[table["index"]] <= 0:
                raise ValueError(f"{where} 主键必须为正整数")
    actual = {p.relative_to(source / "Datas") for p in (source / "Datas").rglob("*.json")}
    if actual != expected:
        raise ValueError(f"未纳入客户端导表的 JSON：{actual - expected}")


def luban(tools, source, *options):
    result = subprocess.run([*tools, "--conf", "luban.conf", "-t", "client",
                             "--strict", "--errorFormat", "json", *options],
                            cwd=source, capture_output=True, encoding="utf-8")
    # Luban 校验失败时也可能写出文件。退出码与独立的 stderr JSON 都要检查。
    if result.returncode:
        raise ValueError(f"Luban 失败，退出码 {result.returncode}\n"
                         f"{result.stdout}\n{result.stderr}")
    report = json.loads(result.stderr)
    if report.get("ok") is not True or report.get("exitCode") != 0 or report.get("errors"):
        raise ValueError(result.stderr)
    return report


def query_schema(tools, source, folder):
    luban(tools, source, "-c", "schema-json", "-x", f"outputCodeDir={folder}")
    return json.loads((folder / "schema.json").read_text("utf-8-sig"))


def run_reader(dotnet, stage, source):
    subprocess.run([dotnet, "build", "Tests/Readback.csproj", "-c", "Release",
                    "--disable-build-servers", "--nologo", "-v:q",
                    f"-p:GeneratedDir={stage / 'cs'}"], cwd=ROOT, check=True)
    subprocess.run([dotnet, ROOT / "Tests/bin/Release/net10.0/Readback.dll",
                    stage / "bin", source / "Datas"], cwd=ROOT, check=True)


def hashes(folder):
    return {p.relative_to(folder).as_posix(): digest(p)
            for p in sorted(folder.rglob("*")) if p.is_file()}


def build(tools, source, stage):
    stage.mkdir()
    schema = query_schema(tools, source, stage / "schema")
    check_rows(source, schema)
    luban(tools, source, "-c", "cs-bin", "-d", "bin", "-x", f"outputCodeDir={stage / 'cs'}",
          "-x", f"outputDataDir={stage / 'bin'}")
    keys = [t["outputDataFile"] for t in schema["tables"]]
    if len(set(key.lower() for key in keys)) != len(keys):
        raise ValueError("表文件逻辑名冲突")
    actual = hashes(stage / "bin")
    if not keys or set(actual) != {f"{key}.bytes" for key in keys}:
        raise ValueError("二进制文件集合与 schema 不符")
    run_reader(tools[0], stage, source)
    manifest = {"target": "client", "toolchainSha256": digest(ROOT / "Tools/toolchain.lock.json"),
                "files": hashes(stage)}
    (stage / "checksums.json").write_text(json.dumps(manifest, indent=2) + "\n",
                                          encoding="utf-8", newline="\n")
    for name, checksum in actual.items():
        print(f"{name} {(stage / 'bin' / name).stat().st_size} bytes SHA256={checksum}")


def export(tools, source, output):
    current = output / "client"
    previous = output / ".previous"
    if previous.exists():
        raise ValueError(f"上次替换中断，检查并恢复 {previous} 后再导出")
    with tempfile.TemporaryDirectory(dir=output) as tmp:
        stage = Path(tmp) / "generated"
        build(tools, source, stage)
        if current.exists():
            if not (current / "checksums.json").is_file() or current.is_symlink():
                raise ValueError(f"拒绝覆盖未受管的输出目录：{current}")
            current.rename(previous)
        try:
            stage.rename(current)
        except OSError:
            if previous.exists():
                previous.rename(current)
            raise
        if previous.exists():
            shutil.rmtree(previous)
        print(f"已导出 {current}")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("action", choices=["setup", "schema", "check", "export", "test"])
    args = parser.parse_args()
    OUTPUT.mkdir(exist_ok=True)
    lock = OUTPUT / ".running"
    try:
        lock.mkdir()
    except FileExistsError:
        raise ValueError(f"已有任务运行；若已中断，请确认后移除 {lock}") from None
    try:
        tools = setup()
        if args.action in ("schema", "check"):
            with tempfile.TemporaryDirectory(dir=OUTPUT) as tmp:
                schema = query_schema(tools, ROOT, Path(tmp))
                if args.action == "schema":
                    print(json.dumps(schema, ensure_ascii=False, indent=2))
                else:
                    check_rows(ROOT, schema)
                    print(json.dumps(luban(tools, ROOT, *VALIDATE)))
        elif args.action == "test":
            from regression import test
            test(tools)
        elif args.action == "export":
            export(tools, ROOT, OUTPUT)
    finally:
        lock.rmdir()


if __name__ == "__main__":
    try:
        main()
    except (ValueError, OSError, subprocess.CalledProcessError) as error:
        sys.exit(f"失败：{error}")
