using System.Collections.Generic;
using Luban.Defs;
using Scriban.Runtime;

namespace Luban.GameFramework
{
    /// <summary>
    /// 给 gf-cs-bin 模板提供标签和引用判断。
    /// </summary>
    public sealed class GfCsharpBinTemplateExtension : ScriptObject
    {
        public static bool GfIsLazyOffset(DefTable table)
        {
            return GfSchema.IsLazyOffset(table);
        }

        public static int GfLruCapacity(DefTable table)
        {
            return GfSchema.GetLruCapacity(table);
        }

        public static string GfTableTier(DefTable table)
        {
            return GfSchema.GetTier(table);
        }

        public static string GfTableGroup(DefTable table)
        {
            return GfSchema.GetGroup(table);
        }

        public static bool GfIsL10n(DefTable table)
        {
            return GfSchema.IsL10n(table);
        }

        public static string GfL10nLang(DefTable table)
        {
            return GfSchema.GetL10nLanguage(table);
        }

        public static string GfKeyKind(DefTable table)
        {
            return GfSchema.GetKeyKind(table);
        }

        public static bool GfHasObjectRef(DefField field)
        {
            return !string.IsNullOrWhiteSpace(GfSchema.GetObjectRefTableName(field));
        }

        public static IReadOnlyList<string> GfOutgoingRefs(DefTable table)
        {
            return GfSchema.GetOutgoingObjectRefs(table);
        }

        public static string GfObjectRefTable(DefField field)
        {
            return GfSchema.GetObjectRefTableName(field);
        }
    }
}
