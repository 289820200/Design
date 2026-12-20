using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Luban.DataExporter.Builtin.Binary;
using Luban.Datas;
using Luban.Defs;
using Luban.Serialization;
using Luban.Types;

namespace Luban.GameFramework
{
    /// <summary>
    /// 按方案写出常规表 Luban 二进制和 lazy_offset 单文件索引。
    /// </summary>
    public static class GfBinary
    {
        public static byte[] ExportRegularTable(List<Record> records)
        {
            var buf = new ByteBuf();
            buf.WriteSize(records.Count);
            foreach (Record record in records)
            {
                record.Data.Apply(BinaryDataVisitor.Ins, buf);
            }

            return buf.CopyData();
        }

        public static byte[] ExportLazyOffsetTable(DefTable table, List<Record> records)
        {
            var payloads = new List<byte[]>(records.Count);
            var keys = new List<byte[]>(records.Count);
            int payloadBytes = 0;
            foreach (Record record in records)
            {
                var payloadBuf = new ByteBuf();
                record.Data.Apply(BinaryDataVisitor.Ins, payloadBuf);
                byte[] payload = payloadBuf.CopyData();
                payloads.Add(payload);
                keys.Add(EncodeKey(table, record));
                payloadBytes += payload.Length;
            }

            using (var indexStream = new MemoryStream())
            using (var writer = new BinaryWriter(indexStream, Encoding.UTF8, true))
            {
                writer.Write(records.Count);
                int offset = 0;
                for (int i = 0; i < records.Count; i++)
                {
                    writer.Write(keys[i]);
                    writer.Write(offset);
                    writer.Write(payloads[i].Length);
                    offset += payloads[i].Length;
                }

                writer.Flush();
                byte[] index = indexStream.ToArray();
                var file = new byte[4 + index.Length + payloadBytes];
                WriteInt32LE(file, 0, index.Length);
                Buffer.BlockCopy(index, 0, file, 4, index.Length);
                int cursor = 4 + index.Length;
                foreach (byte[] payload in payloads)
                {
                    Buffer.BlockCopy(payload, 0, file, cursor, payload.Length);
                    cursor += payload.Length;
                }

                return file;
            }
        }

        public static void ValidateRecordKeys(DefTable table, List<Record> records, Dictionary<string, DefTable> tables, Func<DefTable, HashSet<string>> keySetFactory)
        {
            foreach (Record record in records)
            {
                ValidateBeanKeys(table, record.Data, tables, keySetFactory);
            }
        }

        private static void ValidateBeanKeys(
            DefTable owner,
            DBean bean,
            Dictionary<string, DefTable> tables,
            Func<DefTable, HashSet<string>> keySetFactory)
        {
            if (bean == null)
            {
                return;
            }

            DefBean def = bean.ImplType ?? bean.Type;
            for (int i = 0; i < def.HierarchyExportFields.Count; i++)
            {
                DefField field = def.HierarchyExportFields[i];
                DType value = bean.Fields[i];
                ValidateValueKeys(owner, field.Name, field, field.CType, value, tables, keySetFactory);
            }
        }

        private static void ValidateValueKeys(
            DefTable owner,
            string fieldName,
            DefField field,
            TType type,
            DType value,
            Dictionary<string, DefTable> tables,
            Func<DefTable, HashSet<string>> keySetFactory)
        {
            if (value == null || type == null)
            {
                return;
            }

            string targetName = null;
            if (field != null)
            {
                targetName = GfSchema.GetObjectRefTableName(field) ?? GfSchema.GetValidateTableName(field);
            }

            if (string.IsNullOrWhiteSpace(targetName))
            {
                targetName = type.GetTag("ref") ?? type.GetTag("gf_validate");
                targetName = GfSchema.NormalizeTableName(targetName);
            }

            if (!string.IsNullOrWhiteSpace(targetName) && !(value is DBean) && !(value is DArray) && !(value is DList) && !(value is DSet) && !(value is DMap))
            {
                if (!tables.TryGetValue(targetName, out DefTable target) && !TryFindTable(tables, targetName, out target))
                {
                    throw GfSchema.Fail(owner, fieldName, targetName, "目标表未导出");
                }

                string key = FormatKey(value);
                if (target.IsSingletonTable)
                {
                    return;
                }

                HashSet<string> keys = keySetFactory(target);
                if (!keys.Contains(key))
                {
                    throw GfSchema.Fail(owner, fieldName, target.FullName, "目标键不存在: " + key);
                }
            }

            if (value is DBean child)
            {
                ValidateBeanKeys(owner, child, tables, keySetFactory);
            }
            else if (value is DArray array)
            {
                foreach (DType item in array.Datas)
                {
                    ValidateValueKeys(owner, fieldName, null, array.Type.ElementType, item, tables, keySetFactory);
                }
            }
            else if (value is DList list)
            {
                foreach (DType item in list.Datas)
                {
                    ValidateValueKeys(owner, fieldName, null, list.Type.ElementType, item, tables, keySetFactory);
                }
            }
            else if (value is DSet set)
            {
                foreach (DType item in set.Datas)
                {
                    ValidateValueKeys(owner, fieldName, null, set.Type.ElementType, item, tables, keySetFactory);
                }
            }
            else if (value is DMap map)
            {
                foreach (KeyValuePair<DType, DType> pair in map.DataMap)
                {
                    ValidateValueKeys(owner, fieldName, null, map.Type.KeyType, pair.Key, tables, keySetFactory);
                    ValidateValueKeys(owner, fieldName, null, map.Type.ValueType, pair.Value, tables, keySetFactory);
                }
            }
        }

        public static string ReadRecordKey(DefTable table, Record record)
        {
            DType keyData = record.Data.Fields[table.IndexFieldIdIndex];
            return FormatKey(keyData);
        }

        private static byte[] EncodeKey(DefTable table, Record record)
        {
            DType keyData = record.Data.Fields[table.IndexFieldIdIndex];
            using (var stream = new MemoryStream())
            using (var writer = new BinaryWriter(stream, Encoding.UTF8, true))
            {
                if (keyData is DInt intKey)
                {
                    writer.Write(intKey.Value);
                }
                else if (keyData is DLong longKey)
                {
                    writer.Write(longKey.Value);
                }
                else if (keyData is DString stringKey)
                {
                    byte[] utf8 = Encoding.UTF8.GetBytes(stringKey.Value ?? string.Empty);
                    writer.Write(utf8.Length);
                    writer.Write(utf8);
                }
                else
                {
                    throw GfSchema.Fail(table, table.Index, null, "lazy_offset 主键只允许 int、long、string");
                }

                writer.Flush();
                return stream.ToArray();
            }
        }

        private static string FormatKey(DType value)
        {
            if (value is DInt intKey)
            {
                return intKey.Value.ToString();
            }

            if (value is DLong longKey)
            {
                return longKey.Value.ToString();
            }

            if (value is DString stringKey)
            {
                return stringKey.Value ?? string.Empty;
            }

            return value?.ToString() ?? string.Empty;
        }

        private static bool TryFindTable(Dictionary<string, DefTable> tables, string name, out DefTable table)
        {
            return tables.TryGetValue(name, out table);
        }

        private static void WriteInt32LE(byte[] buffer, int offset, int value)
        {
            buffer[offset] = (byte)value;
            buffer[offset + 1] = (byte)(value >> 8);
            buffer[offset + 2] = (byte)(value >> 16);
            buffer[offset + 3] = (byte)(value >> 24);
        }
    }
}
