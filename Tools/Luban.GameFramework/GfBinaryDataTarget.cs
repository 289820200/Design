using System.Collections.Generic;
using Luban.DataTarget;
using Luban.Defs;

namespace Luban.GameFramework
{
    /// <summary>
    /// gf-bin 数据目标。常规表保持 Luban 二进制，lazy_offset 写单文件索引。
    /// </summary>
    [DataTarget("gf-bin")]
    public sealed class GfBinaryDataTarget : DataTargetBase
    {
        protected override string DefaultOutputFileExt => "bytes";

        public override AggregationType AggregationType => AggregationType.Other;

        public override OutputFile ExportTable(DefTable table, List<Record> records)
        {
            byte[] bytes = GfSchema.IsLazyOffset(table)
                ? GfBinary.ExportLazyOffsetTable(table, records)
                : GfBinary.ExportRegularTable(records);
            return CreateOutputFile(table.OutputDataFile + "." + OutputFileExt, bytes);
        }
    }
}
