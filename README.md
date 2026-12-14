# Design · JSON → Luban → C# / 二进制

在本仓根目录运行，使用 Python 3.10+（Windows 可把 `python3` 换为 `py -3`）。**只需 `export` 就能从空缓存导表并逐行回读**；不需要 Unity、Excel 或全局 .NET。首次联网下载本地 SDK 和生成器，需有解压空间。已验证 Linux x64；工具锁还列出 Windows x64、macOS 和 Linux arm64 的包，未在这些平台验证。请准备系统 `tar` 及 `7z`、`7zz` 或 `bsdtar`；Linux 也支持系统 libarchive 加自动下载的 Python 绑定。系统须满足 [.NET 10 依赖](https://learn.microsoft.com/dotnet/core/install/linux)。

```sh
python3 Scripts/config.py setup    # 可选：预装或检查锁定工具
python3 Scripts/config.py schema   # 只查结构，stdout 为 Luban schema JSON
python3 Scripts/config.py check    # 严格 JSON 预检 + 无代码、数据目标的 Luban 校验
python3 Scripts/config.py export   # 隔离导出 cs-bin + bin，独立 C# 9 回读，成功才替换 .out/client
python3 Scripts/config.py test     # 隔离样例的重跑、负例、独立校验文件检查；不替换正式输出
```

所有入口都先检查工具。`.cache/`、`.out/`、`Tests/bin` 和 `Tests/obj` 是本机生成目录，不提交。首次下载从 [Luban 5.2.0](https://github.com/focus-creative-games/luban/releases/tag/v5.2.0) 和 Microsoft 获取 SDK 10.0.405 与工具，按 `Tools/toolchain.lock.json` 校验；`Tools/Luban.Runtime` 随仓库保留 [Unity Runtime 1.2.0](https://github.com/focus-creative-games/luban_unity/tree/061314200e2f03307c4d90b448e1de7b85431905) 的三个原始 C# 文件和 MIT 许可。未安装 Luban.Agent、MCP 或 Skills。

## 怎么改表

1. 先查 `schema`，确认目标 `client`、`item.TbItem`、主键 `id`、输入 `*@items.json`。`Defines/item.xml` 是程序维护的类型契约；日常只改 `Datas/items.json` 的指定行。非空根数组，正整数主键，字段齐全，不允许重复键、陌生字段、空字符串；`maxStack` 为 1 至 9999 的整数。不得为了通过检查放宽规则。
2. 运行 `check`，成功再 `export`。退出码非零就停止，按 `errors[].code`、`fieldPath` 和日志定位；工具自身可能忽略未知字段，而 `schema` 也不检查行数据。首版预检只支持一表一个 `*@文件.json`、整数主键 map、`int`/`string`；扩表需同步扩展 `Tests/Program.cs` 的字段比对和 `Scripts/regression.py` 夹具。
3. 只提交源头改动，注明表、ID、字段、前后值和检查结果。不直接改输出。导出不会写入 Unity；`.out/client` 是工具专用目录，不放手写文件。异常中断后先确认没有导表进程，检查 `.out/.previous` 并恢复上一次完整快照，再移除残留 `.out/.running` 空目录。

## 怎么验收

`export` 的 `.out/client/` 中，`schema/schema.json` 给出逻辑文件名，`cs/Tables.cs` 从 `loader("item_tbitem")` 取 `ByteBuf`，`cs/item/` 为行与表类型，`bin/item_tbitem.bytes` 是表数据，`checksums.json` 保存相对路径及 SHA-256。默认两行应输出：

```text
PASS TbItem rows=2 first=1001/item.apple/99 unread=0
item_tbitem.bytes 28 bytes SHA256=94a4946dcc3fb85f6a50481ffa89a1d6169eedb43adbbceaf70289bbc206f7e5
```

`test` 成功时生成 `.out/test-report.json`：相同输入两次输出摘要一致；重复主键、范围越界、错误类型、额外字段、缺字段和重复 JSON 键都被拒，上次快照不变。纯数值 20→21 只改变 `.bytes` 和摘要清单。报告的 `validate` 是裸 Luban `-f --strict --errorFormat json -x outputSaver=null` 结果，`rejected` 是项目导出入口结果，两者不可混用。`test` 使用固定测试数据，不代替对实际 JSON 运行 `check` 和 `export`。这不是 Unity 编译或 Player 验证。
