using System;
using System.Collections.Generic;
using System.IO;
using GameFramework.Contracts.Config;

namespace GameFramework.Contracts.Config
{
    /// <summary>
    /// Design 读回用的只读随机访问桩，对应方案中的配置随机读契约。
    /// </summary>
    public interface IConfigRandomAccessSource : IDisposable
    {
        long Length { get; }
        void ReadAt(long offset, byte[] buffer, int bufferOffset, int count);
    }
}

namespace Game.Config
{
    /// <summary>
    /// Design 读回用的固定容量缓存桩。
    /// </summary>
    public sealed class ConfigEntryCache<TKey, TValue>
    {
        private readonly int _capacity;
        private readonly Dictionary<TKey, TValue> _map = new Dictionary<TKey, TValue>();
        private readonly Queue<TKey> _order = new Queue<TKey>();

        public ConfigEntryCache(int capacity)
        {
            _capacity = capacity;
        }

        public int Count => _map.Count;

        public bool TryGet(TKey key, out TValue value)
        {
            return _map.TryGetValue(key, out value);
        }

        public void Put(TKey key, TValue value)
        {
            if (_map.ContainsKey(key))
            {
                _map[key] = value;
                return;
            }

            _map[key] = value;
            _order.Enqueue(key);
            while (_capacity > 0 && _map.Count > _capacity)
            {
                TKey old = _order.Dequeue();
                _map.Remove(old);
            }
        }
    }

    /// <summary>
    /// 读取桩：只按偏移返回原始字节，不解析表记录。
    /// </summary>
    public sealed class FileRandomAccessSource : IConfigRandomAccessSource
    {
        private readonly byte[] _bytes;

        public FileRandomAccessSource(string path)
        {
            _bytes = File.ReadAllBytes(path);
        }

        public long Length => _bytes.Length;

        public void ReadAt(long offset, byte[] buffer, int bufferOffset, int count)
        {
            Buffer.BlockCopy(_bytes, (int)offset, buffer, bufferOffset, count);
        }

        public void Dispose()
        {
        }
    }
}
