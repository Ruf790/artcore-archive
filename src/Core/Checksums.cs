using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace ArtCore.Archive.Core
{
    /// <summary>Whatever is written into it is counted: CRC32 (as in archives) and SHA-256.</summary>
    public sealed class Checksums : Stream
    {
        static readonly uint[] Table = MakeTable();
        readonly SHA256 _sha = SHA256.Create();
        uint _crc = 0xffffffff;
        long _length;
        string? _hash;

        static uint[] MakeTable()
        {
            var t = new uint[256];
            for (uint i = 0; i < 256; i++)
            {
                uint c = i;
                for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xedb88320 ^ (c >> 1) : c >> 1;
                t[i] = c;
            }
            return t;
        }

        public override void Write(byte[] b, int offset, int count)
        {
            for (int i = offset; i < offset + count; i++) _crc = Table[(_crc ^ b[i]) & 0xff] ^ (_crc >> 8);
            _sha.TransformBlock(b, offset, count, null, 0);
            _length += count;
        }

        public string Crc32 => (_crc ^ 0xffffffff).ToString("X8");

        public string Sha256
        {
            get
            {
                if (_hash != null) return _hash;
                _sha.TransformFinalBlock(new byte[0], 0, 0);
                var s = new StringBuilder();
                foreach (var x in _sha.Hash!) s.Append(x.ToString("x2"));
                return _hash = s.ToString();
            }
        }

        public static Checksums OfFile(string path, JobControl? ctl = null, Action<Step>? progress = null)
        {
            var c = new Checksums();
            var b = new byte[1 << 20];
            using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16, FileOptions.SequentialScan))
            {
                long all = Math.Max(1, f.Length);
                int n;
                while (ctl?.Cancelled != true && (n = f.Read(b, 0, b.Length)) > 0)
                {
                    c.Write(b, 0, n);
                    progress?.Invoke(new Step { Percent = (int)(100 * c._length / all), File = Path.GetFileName(path), Total = all });
                }
            }
            return c;
        }

        /// <summary>Does the text that somebody gave ("SHA256: AB CD…", "file.zip  abcd…") have one of the two sums in it?</summary>
        public static bool Match(string text, string crc, string sha)
        {
            foreach (var w in text.Split(new[] { ' ', '\t', '\r', '\n', ':', '=', '*' }, StringSplitOptions.RemoveEmptyEntries))
                if (string.Equals(w, sha, StringComparison.OrdinalIgnoreCase) || string.Equals(w, crc, StringComparison.OrdinalIgnoreCase)) return true;
            var joined = text.Replace(" ", "").Replace("-", "").Trim();
            return string.Equals(joined, sha, StringComparison.OrdinalIgnoreCase);
        }

        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => _length;
        public override long Position { get => _length; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] b, int o, int c) => throw new NotSupportedException();
        public override long Seek(long o, SeekOrigin s) => throw new NotSupportedException();
        public override void SetLength(long v) => throw new NotSupportedException();
        protected override void Dispose(bool d) { if (d) _sha.Dispose(); base.Dispose(d); }
    }

    /// <summary>Text of a file of unknown encoding, for the look at it.</summary>
    public static class TextGuess
    {
        /// <summary>null = this is no text.</summary>
        public static string? Read(byte[] b, string name)
        {
            if (b.Length >= 2 && b[0] == 0xff && b[1] == 0xfe) return Encoding.Unicode.GetString(b, 2, (b.Length - 2) & ~1);
            if (b.Length >= 2 && b[0] == 0xfe && b[1] == 0xff) return Encoding.BigEndianUnicode.GetString(b, 2, (b.Length - 2) & ~1);
            int skip = b.Length >= 3 && b[0] == 0xef && b[1] == 0xbb && b[2] == 0xbf ? 3 : 0;
            int zero = 0;
            foreach (var x in b) if (x == 0) zero++;
            if (zero > 0) return null;
            int end = b.Length;
            // only the beginning of the file was read: the last letter may be cut
            for (int back = 0; back < 4 && end - back > skip; back++)
                try { return new UTF8Encoding(false, true).GetString(b, skip, end - back - skip); }
                catch (DecoderFallbackException) { }
            var nfo = name.EndsWith(".nfo", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".diz", StringComparison.OrdinalIgnoreCase);
            return Encoding.GetEncoding(nfo && Drawn(b) ? 437 : 1251).GetString(b);
        }

        /// <summary>Blocks and lines of the DOS code page: a picture made of letters, not Russian text.</summary>
        static bool Drawn(byte[] b)
        {
            int art = 0, high = 0;
            foreach (var x in b) { if (x >= 0x80) high++; if (x >= 0xb0 && x <= 0xdf || x == 0xfe) art++; }
            return high > 0 && art * 2 > high;
        }
    }
}
