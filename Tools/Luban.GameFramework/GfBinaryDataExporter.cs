using System;
using System.Collections.Generic;
using Luban.DataTarget;
using Luban.Defs;

namespace Luban.GameFramework
{
    /// <summary>
    /// gf-bin 导出器。必须通过 -x dataExporter=gf-bin 启用，并在写文件前做键校验。
    /// </summary>
    [DataExporter("gf-bin")]
    public sealed class GfBinaryDataExporter : DataExporterBase
    {
        protected override void ExportCustom(List<DefTable> tables, OutputFileManifest manifest, IDataTarget dataTarget)
        {
            if (!(dataTarget is GfBinaryDataTarget gfTarget))
            {
                throw new InvalidOperationException("dataExporter=gf-bin 只能搭配 -d gf-bin。");
            }

            GfSchema.ValidateSchema(tables);
            Dictionary<string, DefTable> tableByName = GfSchema.IndexTables(tables);
            GenerationContext ctx = GenerationContext.Current;
            var keyCache = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);

            HashSet<string> KeySetFactory(DefTable table)
            {
                if (keyCache.TryGetValue(table.FullName, out HashSet<string> cached))
                {
                    return cached;
                }

                var keys = new HashSet<string>(StringComparer.Ordinal);
                if (!table.IsSingletonTable)
                {
                    foreach (Record record in ctx.GetTableExportDataList(table))
                    {
                        keys.Add(GfBinary.ReadRecordKey(table, record));
                    }
                }

                keyCache[table.FullName] = keys;
                return keys;
            }

            foreach (DefTable table in tables)
            {
                List<Record> records = ctx.GetTableExportDataList(table);
                GfBinary.ValidateRecordKeys(table, records, tableByName, KeySetFactory);
                manifest.AddFile(gfTarget.ExportTable(table, records));
            }
        }

        public override void Handle(GenerationContext ctx, IDataTarget dataTarget, OutputFileManifest manifest)
        {
            List<DefTable> tables = dataTarget.ExportAllRecords ? ctx.Tables : ctx.ExportTables;
            ExportCustom(tables, manifest, dataTarget);
        }
    }
}
