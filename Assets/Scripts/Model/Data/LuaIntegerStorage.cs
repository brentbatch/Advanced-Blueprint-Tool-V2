using System;
using System.Collections.Generic;
using System.Text;

namespace Assets.Scripts.Model.Data
{
    // Scripted parts store a version 1 Lua table as base64-encoded LZ4 in controller.data.
    // Edit a single integer without reserializing the table's other values.
    internal sealed class LuaIntegerStorage
    {
        private const int MaxPayloadBytes = 64 * 1024;
        private const int CountPosition = 8 * 8;
        private const int LuaString = 4;
        private const int LuaInt8 = 8;
        private static readonly byte[] TableHeader = { (byte)'L', (byte)'U', (byte)'A', 0, 0, 0, 1, 5 };

        private readonly byte[] payload;
        private readonly byte[] fieldName;
        private readonly uint fieldCount;
        private readonly int endPosition;
        private readonly int valuePosition;
        private readonly int valueWidth;
        public int Value { get; }

        private LuaIntegerStorage(byte[] payload, byte[] fieldName, uint fieldCount, int endPosition,
            int valuePosition, int valueWidth, int value)
        {
            this.payload = payload;
            this.fieldName = fieldName;
            this.fieldCount = fieldCount;
            this.endPosition = endPosition;
            this.valuePosition = valuePosition;
            this.valueWidth = valueWidth;
            Value = value;
        }

        public static bool TryRead(string encoded, string name, int defaultValue, out LuaIntegerStorage storage)
        {
            storage = null;
            try
            {
                byte[] bytes;
                if (string.IsNullOrEmpty(encoded))
                {
                    bytes = new byte[13]; // Header, field count and dictionary flag.
                    Array.Copy(TableHeader, bytes, TableHeader.Length);
                }
                else
                {
                    if (encoded.Length > MaxPayloadBytes * 2)
                        return false;
                    bytes = Decompress(Convert.FromBase64String(encoded.PadRight((encoded.Length + 3) & ~3, '=')));
                }

                var reader = new LuaBits(bytes);
                foreach (byte headerByte in TableHeader)
                    if (reader.Read(8) != headerByte)
                        return false;
                uint count = reader.Read(32);
                if (count > bytes.Length || reader.Read(1) != 0)
                    return false;

                int position = -1;
                int width = 0;
                int value = defaultValue;
                for (uint index = 0; index < count; index++)
                {
                    if (reader.Read(8) != LuaString)
                        return false;
                    string key = reader.ReadString();
                    uint type = reader.Read(8);
                    if (key == name)
                    {
                        if (position >= 0)
                            return false;
                        width = type switch { 6 => 32, 7 => 16, LuaInt8 => 8, _ => 0 };
                        if (width == 0)
                            return false;
                        position = reader.Position;
                        uint encodedValue = reader.Read(width);
                        value = width switch
                        {
                            8 => unchecked((sbyte)encodedValue),
                            16 => unchecked((short)encodedValue),
                            _ => unchecked((int)encodedValue)
                        };
                    }
                    else
                    {
                        reader.SkipScalar(type);
                    }
                }

                if (AlignByte(reader.Position) / 8 != bytes.Length)
                    return false;
                byte[] nameBytes = Encoding.UTF8.GetBytes(name);
                if (position < 0 && (AlignByte(reader.Position + 40) / 8 + nameBytes.Length + 2) > MaxPayloadBytes)
                    return false;

                storage = new LuaIntegerStorage(bytes, nameBytes, count, reader.Position, position, width, value);
                return true;
            }
            catch (FormatException)
            {
                return false;
            }
        }

        public string WithValue(int value)
        {
            if (value < sbyte.MinValue || value > sbyte.MaxValue)
                throw new ArgumentOutOfRangeException(nameof(value));

            var updated = (byte[])payload.Clone();
            if (valuePosition >= 0)
            {
                WriteBits(updated, valuePosition, valueWidth, unchecked((uint)value));
            }
            else
            {
                int keyStart = AlignByte(endPosition + 40) / 8;
                Array.Resize(ref updated, keyStart + fieldName.Length + 2);
                WriteBits(updated, CountPosition, 32, fieldCount + 1);
                WriteBits(updated, endPosition, 8, LuaString);
                WriteBits(updated, endPosition + 8, 32, (uint)fieldName.Length);
                Array.Copy(fieldName, 0, updated, keyStart, fieldName.Length);
                updated[updated.Length - 2] = LuaInt8;
                updated[updated.Length - 1] = unchecked((byte)value);
            }

            // A single literal sequence is a complete LZ4 block. These settings tables are small.
            var compressed = new List<byte>(updated.Length + 1 + updated.Length / 255);
            compressed.Add((byte)(Math.Min(15, updated.Length) << 4));
            if (updated.Length >= 15)
            {
                int remaining = updated.Length - 15;
                while (remaining >= 255)
                {
                    compressed.Add(255);
                    remaining -= 255;
                }
                compressed.Add((byte)remaining);
            }
            compressed.AddRange(updated);
            return Convert.ToBase64String(compressed.ToArray()).TrimEnd('=');
        }

        private static byte[] Decompress(byte[] bytes)
        {
            var output = new List<byte>(Math.Min(bytes.Length, MaxPayloadBytes));
            int position = 0;

            int ReadLength(int length)
            {
                if (length != 15)
                    return length;
                int extra;
                do
                {
                    if (position == bytes.Length)
                        throw new FormatException("Truncated LZ4 length.");
                    extra = bytes[position++];
                    length += extra;
                } while (extra == 255);
                return length;
            }

            while (position < bytes.Length)
            {
                int token = bytes[position++];
                int literals = ReadLength(token >> 4);
                if (literals > bytes.Length - position || literals > MaxPayloadBytes - output.Count)
                    break;
                for (int index = 0; index < literals; index++)
                    output.Add(bytes[position++]);
                if (position == bytes.Length)
                    return output.ToArray();
                if (bytes.Length - position < 2)
                    break;

                int offset = bytes[position] | (bytes[position + 1] << 8);
                position += 2;
                int match = ReadLength(token & 15) + 4;
                if (offset == 0 || offset > output.Count || match > MaxPayloadBytes - output.Count)
                    break;
                for (int index = 0; index < match; index++)
                    output.Add(output[output.Count - offset]);
            }
            throw new FormatException("Invalid Lua storage LZ4 block.");
        }

        private static int AlignByte(int position) => (position + 7) & ~7;

        private static void WriteBits(byte[] bytes, int position, int count, uint value)
        {
            for (int index = count - 1; index >= 0; index--, position++)
            {
                int bit = 1 << (7 - position % 8);
                int offset = position / 8;
                bytes[offset] = (byte)(((value >> index) & 1) != 0 ? bytes[offset] | bit : bytes[offset] & ~bit);
            }
        }

        private sealed class LuaBits
        {
            private readonly byte[] bytes;
            public int Position { get; private set; }

            public LuaBits(byte[] bytes) => this.bytes = bytes;

            public uint Read(int count)
            {
                int start = Position;
                Skip(count);
                uint value = 0;
                for (int bit = start; bit < Position; bit++)
                    value = (value << 1) | (uint)((bytes[bit / 8] >> (7 - bit % 8)) & 1);
                return value;
            }

            public string ReadString()
            {
                uint length = Read(32);
                Position = AlignByte(Position);
                if (length > bytes.Length - Position / 8)
                    throw new FormatException("Truncated Lua string.");
                int start = Position / 8;
                Skip((int)length * 8);
                return Encoding.UTF8.GetString(bytes, start, (int)length);
            }

            public void SkipScalar(uint type)
            {
                if (type == LuaString)
                    ReadString();
                else
                    Skip(type switch
                    {
                        1 => 0, // nil
                        2 => 1, // boolean
                        3 or 6 => 32,
                        7 => 16,
                        LuaInt8 => 8,
                        11 => 64, // double used by current fuel and battery points
                        _ => throw new FormatException("Unsupported Lua storage value.")
                    });
            }

            private void Skip(int count)
            {
                if (Position > bytes.Length * 8 - count)
                    throw new FormatException("Truncated Lua storage.");
                Position += count;
            }
        }
    }
}
