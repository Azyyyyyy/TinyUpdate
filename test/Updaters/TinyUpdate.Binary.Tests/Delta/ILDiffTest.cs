using System;
using System.IO;
using System.Linq;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Threading.Tasks;
using NUnit.Framework;
using TinyUpdate.Binary.Delta;
using TinyUpdate.Binary.Delta.ILDiff;
using TinyUpdate.Core.Temporary;
using TinyUpdate.Core.Utils;

namespace TinyUpdate.Binary.Tests.Delta
{
    public class ILDiffTest
    {
        private static string ManagedSamplePath =>
            typeof(TinyUpdate.Core.Logging.LogManager).Assembly.Location;

        [Test]
        public void PeClassifier_ManagedAssembly_IsManagedIlOnly()
        {
            var kind = PeClassifier.ClassifyPe(ManagedSamplePath);
            Assert.AreEqual(PeKind.ManagedIlOnly, kind, ManagedSamplePath);
        }

        [Test]
        public void PeClassifier_NonPe_IsNotPe()
        {
            var path = Path.GetTempFileName();
            try
            {
                File.WriteAllText(path, "{ \"not\": \"a pe\" }");
                Assert.AreEqual(PeKind.NotPe, PeClassifier.ClassifyPe(path));
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Test]
        public void PeClassifier_MissingFile_IsNotPe()
        {
            Assert.AreEqual(PeKind.NotPe, PeClassifier.ClassifyPe(Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".dll")));
        }

        [Test]
        public void DeltaUpdaters_RegistersIlDiff()
        {
            var updater = DeltaUpdaters.GetUpdater(".ildiff");
            Assert.IsNotNull(updater);
            Assert.AreEqual(".ildiff", updater!.Extension);
            Assert.IsNull(updater.IntendedOs);
        }

        [Test]
        public void Create_SameFile_ReturnsFalse_ZeroMethodOps()
        {
            var ildiff = new ILDiff();
            using var temp = new TemporaryFolder();
            var ok = ildiff.CreateDeltaFile(
                temp,
                ManagedSamplePath,
                ManagedSamplePath,
                Path.Combine(temp.Location, "same.ildiff"),
                out var stream);

            Assert.IsFalse(ok);
            Assert.IsNull(stream);
        }

        [Test]
        public void Create_NonPe_ReturnsFalse()
        {
            var path = Path.GetTempFileName();
            File.WriteAllText(path, "hello");
            try
            {
                var ildiff = new ILDiff();
                using var temp = new TemporaryFolder();
                var ok = ildiff.CreateDeltaFile(
                    temp,
                    path,
                    path,
                    Path.Combine(temp.Location, "x.ildiff"),
                    out var stream);
                Assert.IsFalse(ok);
                Assert.IsNull(stream);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Test]
        public async Task CreateApply_SurgicalInPlaceBodyEdit_RoundTripsSha256()
        {
            using var temp = new TemporaryFolder();
            var basePath = Path.Combine(temp.Location, "base.dll");
            var targetPath = Path.Combine(temp.Location, "target.dll");
            var outputPath = Path.Combine(temp.Location, "applied.dll");
            var deltaPath = Path.Combine(temp.Location, "delta.ildiff");

            File.Copy(ManagedSamplePath, basePath, overwrite: true);
            Assert.IsTrue(TrySurgicalFlipMethodBodyByte(basePath, targetPath),
                "Failed to surgically flip a method-body byte in the sample assembly.");

            var baseSha = SHA256Util.CreateSHA256Hash(File.ReadAllBytes(basePath));
            var targetSha = SHA256Util.CreateSHA256Hash(File.ReadAllBytes(targetPath));
            Assert.AreNotEqual(baseSha, targetSha, "Surgical edit should change the file hash.");

            var ildiff = new ILDiff();
            var created = ildiff.CreateDeltaFile(
                temp,
                basePath,
                targetPath,
                deltaPath,
                out var deltaStream);

            Assert.IsTrue(created, "Create should succeed for equal-size in-place body churn.");
            Assert.IsNotNull(deltaStream);
            Assert.Greater(deltaStream!.Length, 0);

            // Persist stream for apply (Create returns a MemoryStream).
            await using (var fs = File.Create(deltaPath))
            {
                deltaStream.Seek(0, SeekOrigin.Begin);
                await deltaStream.CopyToAsync(fs);
            }

            await using var applyStream = File.OpenRead(deltaPath);
            var applied = await ildiff.ApplyDeltaFile(
                temp,
                basePath,
                outputPath,
                deltaPath,
                applyStream);

            Assert.IsTrue(applied, "Apply should succeed for a Create-proven .ildiff.");
            var outputSha = SHA256Util.CreateSHA256Hash(File.ReadAllBytes(outputPath));
            Assert.AreEqual(targetSha, outputSha, "Apply output must match target SHA-256.");
            Assert.IsTrue(File.ReadAllBytes(outputPath).SequenceEqual(File.ReadAllBytes(targetPath)));
        }

        [Test]
        public async Task Apply_WrongBase_ReturnsFalse()
        {
            using var temp = new TemporaryFolder();
            var basePath = Path.Combine(temp.Location, "base.dll");
            var targetPath = Path.Combine(temp.Location, "target.dll");
            var otherPath = Path.Combine(temp.Location, "other.dll");
            var outputPath = Path.Combine(temp.Location, "out.dll");
            var deltaPath = Path.Combine(temp.Location, "delta.ildiff");

            File.Copy(ManagedSamplePath, basePath, overwrite: true);
            Assert.IsTrue(TrySurgicalFlipMethodBodyByte(basePath, targetPath));
            // Different surgical edit → different base bytes for apply.
            Assert.IsTrue(TrySurgicalFlipMethodBodyByte(basePath, otherPath, xorMask: 0x02));

            var ildiff = new ILDiff();
            Assert.IsTrue(ildiff.CreateDeltaFile(temp, basePath, targetPath, deltaPath, out var deltaStream));
            await using (var fs = File.Create(deltaPath))
            {
                deltaStream!.Seek(0, SeekOrigin.Begin);
                await deltaStream.CopyToAsync(fs);
            }

            await using var applyStream = File.OpenRead(deltaPath);
            var applied = await ildiff.ApplyDeltaFile(temp, otherPath, outputPath, deltaPath, applyStream);
            Assert.IsFalse(applied, "Apply must refuse when base_sha256 does not match.");
        }

        /// <summary>
        /// Flips one non-header byte inside the first IL method body so the PE shell
        /// stays identical — the only win shape v0 in-place ILDiff can round-trip.
        /// </summary>
        private static bool TrySurgicalFlipMethodBodyByte(string sourcePath, string destPath, byte xorMask = 0x01)
        {
            var peBytes = File.ReadAllBytes(sourcePath);
            using var ms = new MemoryStream(peBytes, writable: false);
            using var pe = new PEReader(ms, PEStreamOptions.PrefetchEntireImage | PEStreamOptions.LeaveOpen);
            if (!pe.HasMetadata)
            {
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

                MethodBodyBlock body;
                try
                {
                    body = pe.GetMethodBody(rva);
                }
                catch
                {
                    continue;
                }

                // Need at least header + one IL byte to flip.
                if (body.Size < 2)
                {
                    continue;
                }

                if (!IlMethodBodyMap.TryRvaToFileOffset(pe.PEHeaders, rva, out var fileOffset))
                {
                    continue;
                }

                // Flip the first IL byte after a tiny header (size >= 2). For fat headers
                // (flags & 3) == 3 the header is 12 bytes — still safe as long as Size > 12,
                // but flipping byte[1] is fine for tiny bodies which dominate small samples.
                var flipAt = fileOffset + 1;
                if (flipAt >= peBytes.Length)
                {
                    continue;
                }

                var mutated = (byte[])peBytes.Clone();
                mutated[flipAt] ^= xorMask;
                if (mutated[flipAt] == peBytes[flipAt])
                {
                    mutated[flipAt] ^= 0xFF;
                }

                File.WriteAllBytes(destPath, mutated);
                return true;
            }

            return false;
        }
    }
}
