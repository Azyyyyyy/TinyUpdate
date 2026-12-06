using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;

namespace TinyUpdate.Binary.Delta.ILDiff
{
    /// <summary>
    /// Create-time gates + op construction for Option D.
    /// </summary>
    internal static class IlDiffBuilder
    {
        /// <summary>
        /// Attempts to build a shippable <c>.ildiff</c> byte blob for two PE paths.
        /// Returns false (with reason) whenever Option D must decline.
        /// </summary>
        public static bool TryCreate(string originalPath, string newPath, out byte[]? deltaBytes, out string? refuseReason)
        {
            deltaBytes = null;
            refuseReason = null;

            var baseKind = PeClassifier.ClassifyPe(originalPath);
            var newKind = PeClassifier.ClassifyPe(newPath);
            if (baseKind != PeKind.ManagedIlOnly)
            {
                refuseReason = PeClassifier.RefuseReason(baseKind);
                return false;
            }

            if (newKind != PeKind.ManagedIlOnly)
            {
                refuseReason = PeClassifier.RefuseReason(newKind);
                return false;
            }

            if (baseKind != newKind)
            {
                refuseReason = "pe-kind-mismatch";
                return false;
            }

            if (!IlMethodBodyMap.TryBuild(originalPath, out var baseMap, out var baseMapFail))
            {
                refuseReason = baseMapFail ?? "base-map-failed";
                return false;
            }

            if (!IlMethodBodyMap.TryBuild(newPath, out var newMap, out var newMapFail))
            {
                refuseReason = newMapFail ?? "new-map-failed";
                return false;
            }

            // Added/removed methods with bodies cannot be represented by in-place replace.
            foreach (var key in newMap.Keys)
            {
                if (!baseMap.ContainsKey(key))
                {
                    refuseReason = "method-added";
                    return false;
                }
            }

            foreach (var key in baseMap.Keys)
            {
                if (!newMap.ContainsKey(key))
                {
                    refuseReason = "method-removed";
                    return false;
                }
            }

            var ops = new List<IlReplaceBodyOp>();
            foreach (var pair in baseMap)
            {
                var baseRegion = pair.Value;
                var newRegion = newMap[pair.Key];
                if (BodiesEqual(baseRegion.BodyBytes, newRegion.BodyBytes))
                {
                    continue;
                }

                if (newRegion.Length > baseRegion.Length)
                {
                    refuseReason = "body-grows";
                    return false;
                }

                // In-place: patch at the base file offset/capacity with the target body bytes.
                ops.Add(new IlReplaceBodyOp(baseRegion.FileOffset, baseRegion.Length, newRegion.BodyBytes));
            }

            if (ops.Count == 0)
            {
                refuseReason = "zero-method-ops";
                return false;
            }

            byte[] baseBytes;
            byte[] newBytes;
            try
            {
                baseBytes = File.ReadAllBytes(originalPath);
                newBytes = File.ReadAllBytes(newPath);
            }
            catch
            {
                refuseReason = "pe-unreadable";
                return false;
            }

            // Round-trip gate: layout-preserving apply must reproduce the exact target PE.
            var trial = (byte[])baseBytes.Clone();
            if (!IlInPlaceApplier.TryApply(trial, ops, out var applyFail))
            {
                refuseReason = applyFail ?? "round-trip-apply-failed";
                return false;
            }

            if (!BytesEqual(trial, newBytes))
            {
                refuseReason = "round-trip-miss";
                return false;
            }

            var baseSha = Sha256Raw(baseBytes);
            var targetSha = Sha256Raw(newBytes);
            deltaBytes = IlDiffFormat.Encode(baseSha, targetSha, ops);
            return true;
        }

        internal static byte[] Sha256Raw(byte[] data)
        {
            using var sha = SHA256.Create();
            return sha.ComputeHash(data);
        }

        internal static bool BytesEqual(byte[] a, byte[] b)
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

        private static bool BodiesEqual(byte[] a, byte[] b)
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
