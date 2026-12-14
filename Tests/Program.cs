using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Luban;

// 只供仓库外部工具使用：读取生成代码实际请求的文件，逐行与 JSON 核对。
var buffers = new Dictionary<string, ByteBuf>(StringComparer.Ordinal);
var tables = new cfg.Tables(key =>
{
    var bytes = File.ReadAllBytes(Path.Combine(args[0], key + ".bytes"));
    var buf = new ByteBuf(bytes);
    buffers.Add(key, buf);
    return buf;
});
foreach (var pair in buffers)
{
    if (pair.Value.Size != 0)
        throw new InvalidDataException($"{pair.Key}: 剩余 {pair.Value.Size} 字节");
}

using var source = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(args[1], "items.json")));
var items = tables.TbItem;
if (items.DataList.Count != source.RootElement.GetArrayLength() || items.GetOrDefault(-1) != null)
    throw new InvalidDataException("行数或缺失主键查询不符合预期");

foreach (var row in source.RootElement.EnumerateArray())
{
    int id = row.GetProperty("id").GetInt32();
    var item = items.Get(id);
    if (item.Id != id || item.NameKey != row.GetProperty("nameKey").GetString()
        || item.MaxStack != row.GetProperty("maxStack").GetInt32())
        throw new InvalidDataException($"TbItem[{id}] 字段与源数据不一致");
}

var first = items.DataList[0];
Console.WriteLine($"PASS TbItem rows={items.DataList.Count} first={first.Id}/{first.NameKey}/{first.MaxStack} unread=0");
