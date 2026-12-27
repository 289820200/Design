# Design 配置表环境

本仓库只负责 Luban 导表环境，不向 Unity 工程发布产物。

## 运行前提

- PowerShell 7+（`pwsh`）
- .NET SDK 10.0（`dotnet`）
- 已入库的 `Tools/LubanBin`（Luban `5.2.0+fc1d7ce7792393d9928869f610eb3584590c5ac9`）

不需要本机预装旧插件、`.cache`、`.out` 或上次编译的读回程序。`Tools/Luban` 源码 gitlink 可以不检出。

插件 DLL / PDB / 插件 deps 由 `build_plugin.ps1` 从 `Tools/Luban.GameFramework` 源码生成，不入库。`Tools/LubanBin` 只保留锁定的官方 Luban 工具链。`build_plugin.ps1` 会在本地把 `Luban.GameFramework` 登记进 `Luban.deps.json`。

## 锁定

- Luban `5.2.0+fc1d7ce7792393d9928869f610eb3584590c5ac9`
- 目标框架 `net10.0`
- 项目协议：`-c gf-cs-bin -d gf-bin -x dataExporter=gf-bin`

旧插件已隔离到 `Tools/Legacy/`，不会参与加载。

## 使用

```powershell
./build_plugin.ps1
./gen_client.ps1 -Stage official
./gen_client.ps1 -Stage project
./run_acceptance.ps1
```

默认输出：

- `.out/client/code`
- `.out/client/data`

`gen_client.ps1` 先导出到临时目录，校验版本、插件、模板、deps、空产物和旧协议标记。只有全部通过后才替换目标目录。失败或空输出不会覆盖上一版成功产物。

## 标签

- `tier=core|game|lazy`
- `tier=lazy#group=<name>`
- `lazy_offset=true#lru=<正整数>`
- `l10n=true#lang=<code>`
- 运行时语种表源数据是 `Datas/l10n.json` 宽表。各语种表都读这份 JSON，用字段 `alias` 取对应语种列。
- 对象引用：Luban `ref`
- 仅校验：字段 `tags="gf_validate=<表名>"`

## 限制

- 本环境不修改 Unity，也不把生成代码拷进 `GameFramework-Unity`。
- `Tools/Luban` 仍是锁定 commit 的 gitlink；当前使用已入库的 `Tools/LubanBin` 二进制。
- 独立读回会编译生成代码，并用读取桩提供 `ByteBuf` / 随机读 / LRU。表字段和懒表索引由生成代码解析，不代表 Unity 运行时已接入。
