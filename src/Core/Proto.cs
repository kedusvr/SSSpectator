using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace SSSpectator.Core {
    // ScoreSaberのライブ通信(protobuf)を読み書きする最小実装
    public sealed class ProtoReader {
        private readonly byte[] _b;
        private readonly int _end;
        private int _p;
        public int Field { get; private set; }
        private int _wire;

        public ProtoReader(byte[] b) : this(b, 0, b.Length) { }
        private ProtoReader(byte[] b, int start, int length) { _b = b; _p = start; _end = start + length; }

        public bool Next() {
            if (_p >= _end) return false;
            ulong key = Varint();
            Field = (int)(key >> 3);
            _wire = (int)(key & 7);
            return true;
        }

        private ulong Varint() {
            ulong v = 0;
            for (int shift = 0; shift < 64; shift += 7) {
                if (_p >= _end) throw new InvalidDataException("truncated varint");
                byte c = _b[_p++];
                v |= (ulong)(c & 0x7f) << shift;
                if ((c & 0x80) == 0) return v;
            }
            throw new InvalidDataException("varint too long");
        }

        private int Take(int n) {
            if (n < 0 || n > _end - _p) throw new InvalidDataException("truncated field");
            int s = _p;
            _p += n;
            return s;
        }

        private void Expect(int wire) {
            if (_wire != wire) throw new InvalidDataException("unexpected wire type at field " + Field);
        }

        public ulong U() { Expect(0); return Varint(); }
        public int I() => unchecked((int)(long)U());
        public bool B() => U() != 0;
        public float F() { Expect(5); return BitConverter.ToSingle(_b, Take(4)); }
        public string S() {
            Expect(2);
            int n = checked((int)Varint());
            int s = Take(n);
            return Encoding.UTF8.GetString(_b, s, n);
        }
        public ProtoReader M() {
            Expect(2);
            int n = checked((int)Varint());
            return new ProtoReader(_b, Take(n), n);
        }
        public void Skip() {
            switch (_wire) {
                case 0: Varint(); break;
                case 1: Take(8); break;
                case 2: Take(checked((int)Varint())); break;
                case 5: Take(4); break;
                default: throw new InvalidDataException("unsupported wire type");
            }
        }
    }

    public sealed class ProtoWriter {
        private readonly MemoryStream _s = new MemoryStream();
        private void Varint(ulong v) {
            while (v >= 0x80) { _s.WriteByte((byte)(v | 0x80)); v >>= 7; }
            _s.WriteByte((byte)v);
        }
        public ProtoWriter U(int field, ulong v) { Varint((ulong)(field << 3)); Varint(v); return this; }
        public ProtoWriter Bytes(int field, byte[] v) {
            Varint((ulong)((field << 3) | 2));
            Varint((ulong)v.Length);
            _s.Write(v, 0, v.Length);
            return this;
        }
        public ProtoWriter S(int field, string v) => Bytes(field, Encoding.UTF8.GetBytes(v ?? ""));
        public ProtoWriter M(int field, ProtoWriter v) => Bytes(field, v.ToArray());
        public byte[] ToArray() => _s.ToArray();
    }
}
