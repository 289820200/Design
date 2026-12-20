using System;
using System.IO;
using Game.Config.Generated;
using Luban;

namespace Game.Config.Readback
{
    /// <summary>
    /// 编译并读回生成的常规表代码。字段解析走生成类型，不手写表结构。
    /// </summary>
    public static class Program
    {
        public static int Main(string[] args)
        {
            if (args.Length < 1)
            {
                Console.Error.WriteLine("usage: Readback <dataDir>");
                return 2;
            }

            string dataDir = args[0];
            var tables = new Tables();
            tables.LoadRegular(name =>
            {
                string path = Path.Combine(dataDir, name + ".bytes");
                if (!File.Exists(path))
                {
                    throw new FileNotFoundException("缺少常规表 bytes", path);
                }

                return new ByteBuf(File.ReadAllBytes(path));
            });

            ItemConfig item = tables.TbItem.Get(1001);
            if (item.NameKey != "item.1001.name" || item.MaxStack != 99)
            {
                throw new InvalidOperationException("TbItem 读回结果不符合样例数据");
            }

            if (tables.TbGlobalConfig.ConfigVersion != 1)
            {
                throw new InvalidOperationException("TbGlobalConfig 读回结果不符合样例数据");
            }

            foreach (var entry in GfTableLoadSpec.Tables)
            {
                string path = Path.Combine(dataDir, entry.DataFile + ".bytes");
                if (!File.Exists(path))
                {
                    throw new FileNotFoundException("缺少表产物", path);
                }
            }

            Console.WriteLine("generated regular readback ok");
            return 0;
        }
    }
}
