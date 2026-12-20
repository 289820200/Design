using System;

namespace Luban
{
    /// <summary>
    /// Design 读回用的 ByteBuf 读取桩，包装 Luban.Core 的序列化实现。
    /// 不解析任何配置表字段。
    /// </summary>
    public sealed class ByteBuf
    {
        private readonly Serialization.ByteBuf _inner;

        public ByteBuf(byte[] bytes)
        {
            _inner = new Serialization.ByteBuf(bytes);
        }

        public ByteBuf(byte[] bytes, int readIndex, int writeIndex)
        {
            _inner = new Serialization.ByteBuf(bytes, readIndex, writeIndex);
        }

        public int Size => _inner.Size;

        public int ReadSize() => _inner.ReadSize();

        public int ReadInt() => _inner.ReadInt();

        public long ReadLong() => _inner.ReadLong();

        public string ReadString() => _inner.ReadString();

        public byte ReadByte() => _inner.ReadByte();

        public bool ReadBool() => _inner.ReadBool();
    }

    /// <summary>
    /// Design 读回用的 Bean 基类。
    /// </summary>
    public abstract class BeanBase
    {
        public abstract int GetTypeId();
    }

    /// <summary>
    /// Design 读回用的序列化异常。
    /// </summary>
    public sealed class SerializationException : Exception
    {
        public SerializationException()
        {
        }

        public SerializationException(string message) : base(message)
        {
        }
    }
}
