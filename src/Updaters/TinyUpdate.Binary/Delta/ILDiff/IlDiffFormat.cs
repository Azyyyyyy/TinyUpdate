using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace TinyUpdate.Binary.Delta.ILDiff
{
    /// <summary>
    /// One layout-preserving method-body replace in a <c>.ildiff</c> payload.
    /// </summary>
    internal sealed class IlReplaceBodyOp
    {
        public IlReplaceBodyOp(int fileOffset, int capacity, byte[] newBody)
        {
            FileOffset = fileOffset;
            Capacity = capacity;
            NewBody = newBody;
        }

        public int FileOffset { get; }
        public int Capacity { get; }
        public byte[] NewBody { get; }
    }

    /// <summary>
    /// Decoded <c>ILDIF01</c> container.
    /// </summary>
    internal sealed class IlDiffDocument
    {
        public IlDiffDocument(byte[] baseSha256, byte[] targetSha256, IReadOnlyList<IlReplaceBodyOp> ops)
        {
            BaseSha256 = baseSha256;
            TargetSha256 = targetSha256;
            Ops = ops;
        }

        public byte[] BaseSha256 { get; }
        public byte[] TargetSha256 { get; }
        public IReadOnlyList<IlReplaceBodyOp> Ops { get; }
    }

    /// <summary>
    /// Wire format for Option D v0:
    /// <c>ILDIF01 | flags | base_sha256[32] | target_sha256[32] | deflated(ops)</c>.
    /// </summary>
    internal static class IlDiffFormat
    {
        internal static readonly byte[] Magic = Encoding.ASCII.GetBytes("ILDIF01");
        private const byte FlagDeflate = 0x01;
        private const byte OpReplaceMethodBody = 0x01;

        public static byte[] Encode(byte[] baseSha256, byte[] targetSha256, IReadOnlyList<IlReplaceBodyOp> ops)
        {
            if (baseSha256.Length != 32 || targetSha256.Length != 32)
            {
                throw new ArgumentException("SHA-256 digests must be 32 bytes.");
            }

            byte[] payload;
            using (var payloadMs = new MemoryStream())
            {
                using (var bw = new BinaryWriter(payloadMs, Encoding.UTF8, leaveOpen: true))
                {
                    bw.Write(ops.Count);
                    foreach (var op in ops)
                    {
                        bw.Write(OpReplaceMethodBody);
                        bw.Write(op.FileOffset);
                        bw.Write(op.Capacity);
                        bw.Write(op.NewBody.Length);
                        bw.Write(op.NewBody);
                    }
                }

                payload = payloadMs.ToArray();
            }

            byte[] compressed;
            using (var compressedMs = new MemoryStream())
            {
                using (var deflate = new DeflateStream(compressedMs, CompressionLevel.Optimal, leaveOpen: true))
                {
                    deflate.Write(payload, 0, payload.Length);
                }

                compressed = compressedMs.ToArray();
            }

            using var ms = new MemoryStream();
            using (var bw = new BinaryWriter(ms, Encoding.UTF8, leaveOpen: true))
            {
                bw.Write(Magic);
                bw.Write(FlagDeflate);
                bw.Write(baseSha256);
                bw.Write(targetSha256);
                bw.Write(compressed.Length);
                bw.Write(compressed);
            }

            return ms.ToArray();
        }

        public static bool TryDecode(Stream input, out IlDiffDocument? document, out string? failReason)
        {
            document = null;
            failReason = null;

            try
            {
                using var br = new BinaryReader(input, Encoding.UTF8, leaveOpen: true);
                var magic = br.ReadBytes(Magic.Length);
                if (magic.Length != Magic.Length || !BytesEqual(magic, Magic))
                {
                    failReason = "bad-magic";
                    return false;
                }

                var flags = br.ReadByte();
                var baseSha = br.ReadBytes(32);
                var targetSha = br.ReadBytes(32);
                if (baseSha.Length != 32 || targetSha.Length != 32)
                {
                    failReason = "truncated-header";
                    return false;
                }

                var compressedLen = br.ReadInt32();
                if (compressedLen < 0 || compressedLen > 64 * 1024 * 1024)
                {
                    failReason = "bad-payload-length";
                    return false;
                }

                var compressed = br.ReadBytes(compressedLen);
                if (compressed.Length != compressedLen)
                {
                    failReason = "truncated-payload";
                    return false;
                }

                byte[] payload;
                if ((flags & FlagDeflate) != 0)
                {
                    using var compressedMs = new MemoryStream(compressed);
                    using var deflate = new DeflateStream(compressedMs, CompressionMode.Decompress);
                    using var payloadMs = new MemoryStream();
                    deflate.CopyTo(payloadMs);
                    payload = payloadMs.ToArray();
                }
                else
                {
                    payload = compressed;
                }

                using var payloadMs2 = new MemoryStream(payload);
                using var pbr = new BinaryReader(payloadMs2, Encoding.UTF8, leaveOpen: true);
                var opCount = pbr.ReadInt32();
                if (opCount < 0 || opCount > 1_000_000)
                {
                    failReason = "bad-op-count";
                    return false;
                }

                var ops = new List<IlReplaceBodyOp>(opCount);
                for (var i = 0; i < opCount; i++)
                {
                    var tag = pbr.ReadByte();
                    if (tag != OpReplaceMethodBody)
                    {
                        failReason = "unsupported-op";
                        return false;
                    }

                    var fileOffset = pbr.ReadInt32();
                    var capacity = pbr.ReadInt32();
                    var bodyLen = pbr.ReadInt32();
                    if (fileOffset < 0 || capacity <= 0 || bodyLen <= 0 || bodyLen > capacity)
                    {
                        failReason = "bad-op-bounds";
                        return false;
                    }

                    var body = pbr.ReadBytes(bodyLen);
                    if (body.Length != bodyLen)
                    {
                        failReason = "truncated-op-body";
                        return false;
                    }

                    ops.Add(new IlReplaceBodyOp(fileOffset, capacity, body));
                }

                document = new IlDiffDocument(baseSha, targetSha, ops);
                return true;
            }
            catch
            {
                failReason = "decode-exception";
                return false;
            }
        }

        private static bool BytesEqual(byte[] a, byte[] b)
        {
            if (a.Length != b.Length)
            {
                return false;
            }

            for (var i = 0; i < a.Length; i++)
            {
                if (a[i] != b[i])
                {
                    return false;
                }
            }

            return true;
        }
    }
}
