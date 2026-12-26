using System;
using System.Collections.Generic;
using Luban.Defs;
using Luban.Types;

namespace Luban.GameFramework
{
    /// <summary>
    /// 读取并校验 GameFramework 配置表标签、主键和引用方向。
    /// </summary>
    public static class GfSchema
    {
        public const string TierCore = "core";
        public const string TierGame = "game";
        public const string TierLazy = "lazy";

        public static bool IsL10n(DefTable table)
        {
            string tag = table.GetTag("l10n");
            return string.Equals(tag, "true", StringComparison.OrdinalIgnoreCase)
                || string.Equals(tag, "1", StringComparison.Ordinal);
        }

        public static string GetL10nLanguage(DefTable table)
        {
            return table.GetTag("lang") ?? string.Empty;
        }

        public static string GetTier(DefTable table)
        {
            if (IsL10n(table))
            {
                return TierLazy;
            }

            string tag = table.GetTag("tier");
            if (string.IsNullOrWhiteSpace(tag))
            {
                return TierGame;
            }

            return tag.Trim().ToLowerInvariant();
        }

        public static string GetGroup(DefTable table)
        {
            if (IsL10n(table))
            {
                return "l10n_" + GetL10nLanguage(table);
            }

            return table.GetTag("group")?.Trim() ?? string.Empty;
        }

        public static bool IsLazyOffset(DefTable table)
        {
            string tag = table.GetTag("lazy_offset");
            return string.Equals(tag, "true", StringComparison.OrdinalIgnoreCase)
                || string.Equals(tag, "1", StringComparison.Ordinal);
        }

        public static int GetLruCapacity(DefTable table)
        {
            if (int.TryParse(table.GetTag("lru"), out int result) && result > 0)
            {
                return result;
            }

            return 0;
        }

        public static string GetKeyKind(DefTable table)
        {
            if (table.IsSingletonTable)
            {
                return "none";
            }

            TType keyType = table.KeyTType;
            if (keyType is TInt)
            {
                return "int";
            }

            if (keyType is TLong)
            {
                return "long";
            }

            if (keyType is TString)
            {
                return "string";
            }

            return keyType?.TypeName ?? "unknown";
        }

        public static void ValidateSchema(IReadOnlyList<DefTable> tables)
        {
            Dictionary<string, DefTable> tableByName = IndexTables(tables);
            foreach (DefTable table in tables)
            {
                ValidateTableTags(table);
                ValidateOutgoingRefs(table, tableByName);
            }
        }

        public static bool AllowsObjectRef(DefTable source, DefTable target)
        {
            if (source == null || target == null)
            {
                return false;
            }

            if (IsL10n(target))
            {
                return false;
            }

            if (!IsLazyOffset(source) && IsLazyOffset(target))
            {
                return false;
            }

            string sourceTier = GetTier(source);
            string targetTier = GetTier(target);
            if (sourceTier == TierCore)
            {
                return targetTier == TierCore;
            }

            if (sourceTier == TierGame)
            {
                return targetTier == TierCore || targetTier == TierGame;
            }

            if (sourceTier == TierLazy)
            {
                if (targetTier == TierCore || targetTier == TierGame)
                {
                    return true;
                }

                return targetTier == TierLazy
                    && string.Equals(GetGroup(source), GetGroup(target), StringComparison.Ordinal);
            }

            return false;
        }

        public static IReadOnlyList<string> GetOutgoingObjectRefs(DefTable table)
        {
            var result = new List<string>();
            if (table?.ValueTType?.DefBean == null)
            {
                return result;
            }

            var seen = new HashSet<string>(StringComparer.Ordinal);
            var visited = new HashSet<DefBean>();
            CollectBeanOutgoingRefs(table.ValueTType.DefBean, result, seen, visited);
            return result;
        }

        private static void CollectBeanOutgoingRefs(
            DefBean bean,
            List<string> result,
            HashSet<string> seen,
            HashSet<DefBean> visited)
        {
            if (bean == null || !visited.Add(bean))
            {
                return;
            }

            foreach (DefField field in bean.HierarchyExportFields)
            {
                CollectTypeOutgoingRefs(field, field.CType, result, seen, visited);
            }

            foreach (DefBean child in bean.HierarchyNotAbstractChildren)
            {
                CollectBeanOutgoingRefs(child, result, seen, visited);
            }
        }

        private static void CollectTypeOutgoingRefs(
            DefField field,
            TType type,
            List<string> result,
            HashSet<string> seen,
            HashSet<DefBean> visited)
        {
            if (type == null)
            {
                return;
            }

            string objectRef = field != null ? GetObjectRefTableName(field) : FindRefTableName(type);
            if (!string.IsNullOrWhiteSpace(objectRef) && seen.Add(objectRef))
            {
                result.Add(objectRef);
            }

            if (type is TBean bean)
            {
                CollectBeanOutgoingRefs(bean.DefBean, result, seen, visited);
            }
            else if (type is TArray array)
            {
                CollectTypeOutgoingRefs(null, array.ElementType, result, seen, visited);
            }
            else if (type is TList list)
            {
                CollectTypeOutgoingRefs(null, list.ElementType, result, seen, visited);
            }
            else if (type is TSet set)
            {
                CollectTypeOutgoingRefs(null, set.ElementType, result, seen, visited);
            }
            else if (type is TMap map)
            {
                CollectTypeOutgoingRefs(null, map.KeyType, result, seen, visited);
                CollectTypeOutgoingRefs(null, map.ValueType, result, seen, visited);
            }
        }

        public static Dictionary<string, DefTable> IndexTables(IReadOnlyList<DefTable> tables)
        {
            var map = new Dictionary<string, DefTable>(StringComparer.Ordinal);
            foreach (DefTable table in tables)
            {
                map[table.FullName] = table;
                map[table.Name] = table;
            }

            return map;
        }

        public static string GetObjectRefTableName(DefField field)
        {
            if (field == null)
            {
                return null;
            }

            if (!string.IsNullOrWhiteSpace(field.GetTag("gf_validate")))
            {
                return null;
            }

            return FindRefTableName(field.CType);
        }

        public static string GetValidateTableName(DefField field)
        {
            if (field == null)
            {
                return null;
            }

            string tag = field.GetTag("gf_validate");
            if (!string.IsNullOrWhiteSpace(tag))
            {
                return tag.Trim();
            }

            return FindTagTableName(field.CType, "gf_validate");
        }

        private static void ValidateTableTags(DefTable table)
        {
            if (IsL10n(table))
            {
                if (string.IsNullOrWhiteSpace(GetL10nLanguage(table)))
                {
                    throw Fail(table, null, null, "l10n=true 缺少 lang=<语言代码>");
                }
            }
            else
            {
                string tier = GetTier(table);
                if (tier != TierCore && tier != TierGame && tier != TierLazy)
                {
                    throw Fail(table, null, null, "tier=" + tier + " 非法，只允许 core / game / lazy");
                }

                if (tier == TierLazy && string.IsNullOrWhiteSpace(GetGroup(table)))
                {
                    throw Fail(table, null, null, "tier=lazy 必须写 group=<name>");
                }
            }

            if (IsLazyOffset(table))
            {
                if (!table.IsMapTable || table.IndexList.Count != 1)
                {
                    throw Fail(table, null, null, "lazy_offset=true 必须是单主键 map");
                }

                if (GetLruCapacity(table) <= 0)
                {
                    throw Fail(table, null, null, "lazy_offset=true 必须写 lru=<正整数>");
                }

                string keyKind = GetKeyKind(table);
                if (keyKind != "int" && keyKind != "long" && keyKind != "string")
                {
                    throw Fail(table, null, null, "lazy_offset 主键只允许 int、long、string，实际是 " + keyKind);
                }
            }
        }

        private static void ValidateOutgoingRefs(DefTable table, Dictionary<string, DefTable> tableByName)
        {
            if (table.ValueTType?.DefBean == null)
            {
                return;
            }

            var visited = new HashSet<DefBean>();
            ValidateBeanRefs(table, table.ValueTType.DefBean, tableByName, visited);
        }

        private static void ValidateBeanRefs(
            DefTable owner,
            DefBean bean,
            Dictionary<string, DefTable> tableByName,
            HashSet<DefBean> visited)
        {
            if (bean == null || !visited.Add(bean))
            {
                return;
            }

            foreach (DefField field in bean.HierarchyExportFields)
            {
                ValidateFieldRefs(owner, field.Name, field, field.CType, tableByName, visited);
            }

            foreach (DefBean child in bean.HierarchyNotAbstractChildren)
            {
                ValidateBeanRefs(owner, child, tableByName, visited);
            }
        }

        private static void ValidateFieldRefs(
            DefTable owner,
            string fieldName,
            DefField field,
            TType type,
            Dictionary<string, DefTable> tableByName,
            HashSet<DefBean> visited)
        {
            if (type == null)
            {
                return;
            }

            string objectRef = FindRefTableName(type);
            string validateRef = field != null ? GetValidateTableName(field) : FindTagTableName(type, "gf_validate");
            if (!string.IsNullOrWhiteSpace(objectRef) && !string.IsNullOrWhiteSpace(validateRef))
            {
                throw Fail(owner, fieldName, objectRef, "同一字段不能同时声明对象引用和仅校验");
            }

            if (!string.IsNullOrWhiteSpace(objectRef))
            {
                DefTable target = ResolveTable(tableByName, objectRef);
                if (target == null)
                {
                    throw Fail(owner, fieldName, objectRef, "对象引用的目标表未导出");
                }

                if (!AllowsObjectRef(owner, target))
                {
                    throw Fail(owner, fieldName, target.FullName, "禁止的对象引用方向");
                }
            }

            if (!string.IsNullOrWhiteSpace(validateRef))
            {
                DefTable target = ResolveTable(tableByName, validateRef);
                if (target == null)
                {
                    throw Fail(owner, fieldName, validateRef, "仅校验的目标表未导出");
                }
            }

            if (type is TBean bean)
            {
                ValidateBeanRefs(owner, bean.DefBean, tableByName, visited);
            }
            else if (type is TArray array)
            {
                ValidateFieldRefs(owner, fieldName, null, array.ElementType, tableByName, visited);
            }
            else if (type is TList list)
            {
                ValidateFieldRefs(owner, fieldName, null, list.ElementType, tableByName, visited);
            }
            else if (type is TSet set)
            {
                ValidateFieldRefs(owner, fieldName, null, set.ElementType, tableByName, visited);
            }
            else if (type is TMap map)
            {
                ValidateFieldRefs(owner, fieldName, null, map.KeyType, tableByName, visited);
                ValidateFieldRefs(owner, fieldName, null, map.ValueType, tableByName, visited);
            }
        }

        private static DefTable ResolveTable(Dictionary<string, DefTable> tableByName, string name)
        {
            string key = NormalizeTableName(name);
            return tableByName.TryGetValue(key, out DefTable table) ? table : null;
        }

        private static string FindRefTableName(TType type)
        {
            return FindTagTableName(type, "ref");
        }

        private static string FindTagTableName(TType type, string tagName)
        {
            if (type == null)
            {
                return null;
            }

            string tag = type.GetTag(tagName);
            if (!string.IsNullOrWhiteSpace(tag))
            {
                return NormalizeTableName(tag);
            }

            if (type is TArray array)
            {
                return FindTagTableName(array.ElementType, tagName);
            }

            if (type is TList list)
            {
                return FindTagTableName(list.ElementType, tagName);
            }

            if (type is TSet set)
            {
                return FindTagTableName(set.ElementType, tagName);
            }

            if (type is TMap map)
            {
                string value = FindTagTableName(map.ValueType, tagName);
                return value ?? FindTagTableName(map.KeyType, tagName);
            }

            return null;
        }

        public static string NormalizeTableName(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                return raw;
            }

            string text = raw.Trim().TrimEnd('?');
            int at = text.IndexOf('@');
            if (at >= 0)
            {
                text = text.Substring(at + 1);
            }

            return text;
        }

        public static InvalidOperationException Fail(DefTable source, string field, string target, string reason)
        {
            return new InvalidOperationException(
                "[gf] 源表 " + (source?.FullName ?? "?")
                + " 字段 " + (field ?? "-")
                + " 目标表 " + (target ?? "-")
                + " 原因 " + reason);
        }
    }
}
