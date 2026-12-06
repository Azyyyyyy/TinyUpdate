using System;
using System.IO;
using System.Reflection.PortableExecutable;

namespace TinyUpdate.Binary.Delta.ILDiff
{
    /// <summary>
    /// Fast PE kind gate using <see cref="PEReader"/> (no dnlib).
    /// </summary>
    public static class PeClassifier
    {
        /// <summary>
        /// Classifies a PE on disk for Option D eligibility.
        /// R2R is checked before ILOnly because R2R images often still set ILOnly.
        /// </summary>
        public static PeKind ClassifyPe(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            {
                return PeKind.NotPe;
            }

            try
            {
                using var fs = File.OpenRead(path);
                return ClassifyPe(fs);
            }
            catch
            {
                return PeKind.NotPe;
            }
        }

        /// <summary>
        /// Classifies a PE from an open readable stream (position restored).
        /// </summary>
        public static PeKind ClassifyPe(Stream stream)
        {
            var start = stream.CanSeek ? stream.Position : 0L;
            try
            {
                using var pe = new PEReader(stream, PEStreamOptions.LeaveOpen);
                if (!pe.HasMetadata || pe.PEHeaders.CorHeader is null)
                {
                    return PeKind.NativeOrUnmanaged;
                }

                var cor = pe.PEHeaders.CorHeader;

                // READYTORUN_HEADER lives in ManagedNativeHeaderDirectory.
                if (cor.ManagedNativeHeaderDirectory.Size > 0)
                {
                    return PeKind.ReadyToRun;
                }

                if ((cor.Flags & CorFlags.ILOnly) == 0)
                {
                    return PeKind.MixedMode;
                }

                // Reference assemblies are not useful runtime body deltas.
                if ((cor.Flags & CorFlags.ILLibrary) != 0)
                {
                    return PeKind.NativeOrUnmanaged;
                }

                return PeKind.ManagedIlOnly;
            }
            catch
            {
                return PeKind.NotPe;
            }
            finally
            {
                if (stream.CanSeek)
                {
                    stream.Position = start;
                }
            }
        }

        /// <summary>
        /// Maps a refuse kind to a short create-telemetry reason token.
        /// </summary>
        public static string RefuseReason(PeKind kind) => kind switch
        {
            PeKind.NotPe => "pe-kind-not-pe",
            PeKind.NativeOrUnmanaged => "pe-kind-native",
            PeKind.MixedMode => "pe-kind-mixed",
            PeKind.ReadyToRun => "pe-kind-r2r",
            PeKind.ManagedIlOnly => "pe-kind-ok",
            _ => "pe-kind-unknown",
        };
    }
}
