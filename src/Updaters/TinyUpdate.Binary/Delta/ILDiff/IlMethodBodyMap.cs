using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text;

namespace TinyUpdate.Binary.Delta.ILDiff
{
    /// <summary>
    /// One method body region in a managed PE (file offset + raw PE bytes).
    /// </summary>
    internal readonly struct MethodBodyRegion
    {
        public MethodBodyRegion(string key, int fileOffset, byte[] bodyBytes)
        {
            Key = key;
            FileOffset = fileOffset;
            BodyBytes = bodyBytes;
        }

        public string Key { get; }
        public int FileOffset { get; }
        public byte[] BodyBytes { get; }
        public int Length => BodyBytes.Length;
    }

    /// <summary>
    /// Builds stable method-body maps for create-time diffing.
    /// </summary>
    internal static class IlMethodBodyMap
    {
        /// <summary>
        /// Enumerates IL method bodies keyed for cross-assembly matching.
        /// Returns <c>false</c> when duplicate keys make the map ambiguous.
        /// </summary>
        public static bool TryBuild(string pePath, out Dictionary<string, MethodBodyRegion> regions, out string? failReason)
        {
            regions = new Dictionary<string, MethodBodyRegion>(StringComparer.Ordinal);
            failReason = null;

            byte[] peBytes;
            try
            {
                peBytes = File.ReadAllBytes(pePath);
            }
            catch
            {
                failReason = "pe-unreadable";
                return false;
            }

            using var ms = new MemoryStream(peBytes, writable: false);
            using var pe = new PEReader(ms, PEStreamOptions.PrefetchEntireImage | PEStreamOptions.LeaveOpen);
            if (!pe.HasMetadata)
            {
                failReason = "pe-kind-native";
                return false;
            }

            var md = pe.GetMetadataReader();
            foreach (var handle in md.MethodDefinitions)
            {
                var method = md.GetMethodDefinition(handle);
                var rva = method.RelativeVirtualAddress;
                if (rva == 0)
                {
                    continue;
                }

                // Skip abstract / runtime / PInvoke / internal-call style methods with no IL body.
                var attrs = method.Attributes;
                if ((attrs & MethodAttributes.Abstract) != 0 ||
                    (attrs & MethodAttributes.PinvokeImpl) != 0)
                {
                    continue;
                }

                MethodBodyBlock body;
                try
                {
                    body = pe.GetMethodBody(rva);
                }
                catch
                {
                    continue;
                }

                if (body.Size <= 0)
                {
                    continue;
                }

                if (!TryRvaToFileOffset(pe.PEHeaders, rva, out var fileOffset))
                {
                    failReason = "rva-unmapped";
                    return false;
                }

                if (fileOffset < 0 || fileOffset + body.Size > peBytes.Length)
                {
                    failReason = "body-out-of-range";
                    return false;
                }

                var bodyBytes = new byte[body.Size];
                Buffer.BlockCopy(peBytes, fileOffset, bodyBytes, 0, body.Size);

                var key = BuildMethodKey(md, method);
                if (regions.ContainsKey(key))
                {
                    failReason = "unmappable-duplicate-key";
                    return false;
                }

                regions[key] = new MethodBodyRegion(key, fileOffset, bodyBytes);
            }

            return true;
        }

        internal static string BuildMethodKey(MetadataReader md, MethodDefinition method)
        {
            var typeKey = GetTypeKey(md, method.GetDeclaringType());
            var name = md.GetString(method.Name);
            var sig = md.GetBlobBytes(method.Signature);
            var sb = new StringBuilder(typeKey.Length + name.Length + sig.Length * 2 + 4);
            sb.Append(typeKey);
            sb.Append('\u001f');
            sb.Append(name);
            sb.Append('\u001f');
            // Signature blob as hex; tokens alone are unsafe across recompiles.
            for (var i = 0; i < sig.Length; i++)
            {
                sb.Append(sig[i].ToString("X2"));
            }

            return sb.ToString();
        }

        private static string GetTypeKey(MetadataReader md, TypeDefinitionHandle handle)
        {
            var type = md.GetTypeDefinition(handle);
            var name = md.GetString(type.Name);
            if (type.IsNested)
            {
                return GetTypeKey(md, type.GetDeclaringType()) + "+" + name;
            }

            var ns = md.GetString(type.Namespace);
            return string.IsNullOrEmpty(ns) ? name : ns + "." + name;
        }

        internal static bool TryRvaToFileOffset(PEHeaders headers, int rva, out int fileOffset)
        {
            foreach (var section in headers.SectionHeaders)
            {
                var size = Math.Max(section.VirtualSize, section.SizeOfRawData);
                if (rva >= section.VirtualAddress && rva < section.VirtualAddress + size)
                {
                    fileOffset = section.PointerToRawData + (rva - section.VirtualAddress);
                    return true;
                }
            }

            fileOffset = 0;
            return false;
        }
    }
}
