using System;
using System.IO;
using Game.Config;
using Game.Config.Generated;
using Luban;

namespace Game.Config.Readback
{
    /// <summary>
    /// 编译生成的懒表代码，并通过生成的 Get 读回首、中、末行。
    /// 宿主只负责切出 4 字节索引长度和索引块；行解析不手写。
    /// </summary>
    public static class LazyProgram
    {
        public static int Main(string[] args)
        {
            if (args.Length < 1)
            {
                Console.Error.WriteLine("usage: LazyReadback <story.bytes>");
                return 2;
            }

            string path = args[0];
            byte[] bytes = File.ReadAllBytes(path);
            if (bytes.Length < 8)
            {
                throw new InvalidOperationException("lazy_offset 文件过短");
            }

            int indexByteLength = bytes[0] | (bytes[1] << 8) | (bytes[2] << 16) | (bytes[3] << 24);
            if (indexByteLength <= 0 || 4 + indexByteLength > bytes.Length)
            {
                throw new InvalidOperationException("lazy_offset 索引长度非法");
            }

            byte[] index = new byte[indexByteLength];
            Buffer.BlockCopy(bytes, 4, index, 0, indexByteLength);
            var table = new TbStory(new FileRandomAccessSource(path), new ByteBuf(index));

            AssertRow(table, 1, "first");
            AssertRow(table, 7, "middle");
            AssertRow(table, 9, "last");
            Console.WriteLine("generated lazy first/middle/last readback ok");
            return 0;
        }

        private static void AssertRow(TbStory table, int id, string text)
        {
            Story row = table.Get(id);
            if (row.Id != id || row.Text != text)
            {
                throw new InvalidOperationException("lazy_offset 读回结果不符合样例数据: " + id);
            }
        }
    }
}
