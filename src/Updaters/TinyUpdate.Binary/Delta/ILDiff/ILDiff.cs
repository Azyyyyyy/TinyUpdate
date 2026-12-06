using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using TinyUpdate.Core.Extensions;
using TinyUpdate.Core.Logging;
using TinyUpdate.Core.Temporary;
using TinyUpdate.Core.Update;

namespace TinyUpdate.Binary.Delta.ILDiff
{
    /// <summary>
    /// Option D gated challenger: method-body <c>.ildiff</c> with PE-kind / zero-ops /
    /// round-trip SHA gates and layout-preserving in-place apply.
    /// </summary>
    public sealed class ILDiff : IDeltaUpdate
    {
        private readonly ILogger _logger = LogManager.CreateLogger(nameof(ILDiff));

        /// <inheritdoc cref="IDeltaUpdate.Extension"/>
        public string Extension => ".ildiff";

        /// <inheritdoc cref="ISpecificOs.IntendedOs"/>
        public OSPlatform? IntendedOs => null;

        /// <inheritdoc cref="IDeltaUpdate.CreateDeltaFile"/>
        public bool CreateDeltaFile(
            TemporaryFolder tempFolder,
            string originalFileLocation,
            string newFileLocation,
            string deltaFileLocation,
            out Stream? deltaFileStream,
            Action<double>? progress = null)
        {
            deltaFileStream = null;
            progress?.Invoke(0d);

            if (!IlDiffBuilder.TryCreate(originalFileLocation, newFileLocation, out var deltaBytes, out var reason))
            {
                _logger.Warn("ILDiff declined Create for {0}: {1}", originalFileLocation, reason ?? "unknown");
                progress?.Invoke(1d);
                return false;
            }

            deltaFileStream = new MemoryStream(deltaBytes!, writable: false);
            progress?.Invoke(1d);
            return true;
        }

        /// <inheritdoc cref="IDeltaUpdate.ApplyDeltaFile"/>
        public async Task<bool> ApplyDeltaFile(
            TemporaryFolder tempFolder,
            string originalFileLocation,
            string newFileLocation,
            string deltaFileName,
            Stream deltaFileStream,
            Action<double>? progress = null)
        {
            progress?.Invoke(0d);

            // Materialize delta into a seekable buffer.
            MemoryStream deltaMs;
            if (deltaFileStream is MemoryStream existing && existing.CanSeek)
            {
                existing.Seek(0, SeekOrigin.Begin);
                deltaMs = existing;
            }
            else
            {
                deltaMs = new MemoryStream();
                await deltaFileStream.CopyToAsync(deltaMs).ConfigureAwait(false);
                deltaMs.Seek(0, SeekOrigin.Begin);
                deltaFileStream.Dispose();
            }

            if (!IlDiffFormat.TryDecode(deltaMs, out var document, out var decodeReason) || document is null)
            {
                _logger.Warn("ILDiff Apply decode failed ({0}): {1}", decodeReason ?? "unknown", deltaFileName);
                return false;
            }

            progress?.Invoke(0.2d);

            // If base and output are the same path, snapshot the base first.
            TemporaryFile? tmpBase = null;
            var basePath = originalFileLocation;
            if (string.Equals(originalFileLocation, newFileLocation, StringComparison.OrdinalIgnoreCase))
            {
                tmpBase = tempFolder.CreateTemporaryFile();
                File.Copy(originalFileLocation, tmpBase.Location, overwrite: true);
                basePath = tmpBase.Location;
            }

            try
            {
                var baseKind = PeClassifier.ClassifyPe(basePath);
                if (baseKind != PeKind.ManagedIlOnly)
                {
                    _logger.Warn("ILDiff Apply refused pe-kind ({0}) on {1}",
                        PeClassifier.RefuseReason(baseKind), basePath);
                    return false;
                }

                byte[] baseBytes;
                try
                {
                    baseBytes = File.ReadAllBytes(basePath);
                }
                catch (Exception e)
                {
                    _logger.Error(e);
                    return false;
                }

                // base_sha256 gate before mutate.
                var actualBaseSha = IlDiffBuilder.Sha256Raw(baseBytes);
                if (!IlDiffBuilder.BytesEqual(actualBaseSha, document.BaseSha256))
                {
                    _logger.Warn("ILDiff Apply base_sha256 mismatch for {0}", basePath);
                    return false;
                }

                progress?.Invoke(0.5d);

                if (!IlInPlaceApplier.TryApply(baseBytes, document.Ops, out var applyReason))
                {
                    _logger.Warn("ILDiff Apply failed ({0}) for {1}", applyReason ?? "unknown", basePath);
                    return false;
                }

                progress?.Invoke(0.8d);

                var directory = Path.GetDirectoryName(newFileLocation);
                if (!string.IsNullOrEmpty(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                File.WriteAllBytes(newFileLocation, baseBytes);

                // Target SHA is enforced by BinaryApplier.CheckUpdatedFile; soft-check here for early fail.
                var actualTarget = IlDiffBuilder.Sha256Raw(baseBytes);
                if (!IlDiffBuilder.BytesEqual(actualTarget, document.TargetSha256))
                {
                    _logger.Warn("ILDiff Apply target_sha256 mismatch after patch for {0}", newFileLocation);
                    try
                    {
                        File.Delete(newFileLocation);
                    }
                    catch
                    {
                        // ignored — caller will also fail the update
                    }

                    return false;
                }

                progress?.Invoke(1d);
                return true;
            }
            finally
            {
                tmpBase?.Dispose();
            }
        }
    }
}
