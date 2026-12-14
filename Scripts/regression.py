"""在隔离副本验证官方命令的真实行为和封装的额外约束。"""
import json
import shutil
import subprocess
import tempfile
from pathlib import Path

from config import OUTPUT, ROOT, VALIDATE, export, hashes, query_schema


def require(condition, message):
    if not condition:
        raise AssertionError(message)


def probe(tools, source, expected_code):
    before = hashes(source)
    result = subprocess.run([*tools, "--conf", "luban.conf", "-t", "client",
                             "--strict", "--errorFormat", "json", *VALIDATE],
                            cwd=source, capture_output=True, encoding="utf-8")
    report = json.loads(result.stderr)
    errors = [entry["code"] for entry in report["errors"]]
    expected_exit = int(expected_code is not None)
    require(result.returncode == report["exitCode"] == expected_exit
            and report["ok"] == (not expected_exit)
            and errors == ([expected_code] if expected_code else []), result.stderr)
    require(before == hashes(source), "独立校验在输入目录新增、删除或改变了文件")
    return {"exitCode": result.returncode, "errors": errors, "changedFiles": []}


def test(tools):
    evidence = {"validate": {}, "rejected": []}
    with tempfile.TemporaryDirectory(prefix="case with space ", dir=OUTPUT) as temp:
        root = Path(temp)
        source = root / "source"
        shutil.copytree(ROOT / "Defines", source / "Defines")
        shutil.copyfile(ROOT / "luban.conf", source / "luban.conf")
        (source / "Datas").mkdir()
        path = source / "Datas/items.json"
        sample = [
            {"id": 1001, "nameKey": "item.apple", "maxStack": 99},
            {"id": 1002, "nameKey": "item.pear", "maxStack": 20},
        ]

        def write(**changes):
            path.write_text(json.dumps([sample[0], dict(sample[1], **changes)]), "utf-8")

        write()
        schema = query_schema(tools, source, root / "schema")
        require([t["outputDataFile"] for t in schema["tables"]] == ["item_tbitem"],
                "请在增加表时同步扩展回归夹具与回读测试")
        evidence["validate"]["valid"] = probe(tools, source, None)
        export(tools, source, root)
        baseline = hashes(root / "client")
        evidence["baseline"] = baseline
        export(tools, source, root)
        require(hashes(root / "client") == baseline, "相同输入的两次导出不同")
        evidence["identicalRerun"] = True

        for name, changes, expected, reason in [
            ("duplicateId", {"id": 1001}, "error.data.duplicate_key", "error.data.duplicate_key"),
            ("range", {"maxStack": 0}, "error.cli.validation_fail", "error.cli.validation_fail"),
            ("wrongType", {"maxStack": "11"}, "error.data.parse_failed", "需要受支持的类型"),
            ("extraField", {"maxStak": 88}, None, "字段不符"),
            ("missingField", {}, None, "字段不符"),
            ("duplicateKey", {}, None, "重复 JSON 键"),
        ]:
            write(**changes)
            if name == "missingField":
                path.write_text('[{"id":1,"nameKey":"item.apple"}]', "utf-8")
            elif name == "duplicateKey":
                path.write_text('[{"id":1,"id":2,"nameKey":"item.apple","maxStack":1}]', "utf-8")
            else:
                evidence["validate"][name] = probe(tools, source, expected)
            if name == "range":
                require(schema == query_schema(tools, source, root / "bad-schema-query"),
                        "schema 查询的结果受错误数据影响")
                evidence["schemaIgnoresRangeError"] = True
            try:
                export(tools, source, root)
            except ValueError as error:
                require(reason in str(error), str(error))
            else:
                raise AssertionError(f"非法输入被接受：{name}")
            require(hashes(root / "client") == baseline, f"{name} 破坏了上一份产物")
            evidence["rejected"].append(name)
            print(f"PASS rejected {name}; previous snapshot unchanged", flush=True)

        write(maxStack=21)
        export(tools, source, root)
        after = hashes(root / "client")
        changes = sorted(k for k in baseline.keys() | after.keys() if baseline.get(k) != after.get(k))
        require(changes == ["bin/item_tbitem.bytes", "checksums.json"], str(changes))
        evidence["changedAfterValueEdit"] = changes
    text = json.dumps(evidence, indent=2) + "\n"
    (OUTPUT / "test-report.json").write_text(text, encoding="utf-8", newline="\n")
    print(text)
