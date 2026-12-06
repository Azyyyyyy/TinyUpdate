using System;
using System.Collections.Generic;

namespace TinyUpdate.Binary.Delta.ILDiff
{
    /// <summary>
    /// Layout-preserving PE mutator: overwrite method-body slots and NOP-pad.
    /// </summary>
    internal static class IlInPlaceApplier
    {
        private const byte Nop = 0x00; // IL nop

        /// <summary>
        /// Applies replace-body ops to a mutable PE image. Returns false on bounds errors.
        /// </summary>
        public static bool TryApply(byte[] peImage, IReadOnlyList<IlReplaceBodyOp> ops, out string? failReason)
        {
            failReason = null;
            foreach (var op in ops)
            {
                if (op.FileOffset < 0 ||
                    op.Capacity <= 0 ||
                    op.NewBody.Length == 0 ||
                    op.NewBody.Length > op.Capacity ||
                    op.FileOffset + op.Capacity > peImage.Length)
                {
                    failReason = "apply-bounds";
                    return false;
                }

                Buffer.BlockCopy(op.NewBody, 0, peImage, op.FileOffset, op.NewBody.Length);
                for (var i = op.NewBody.Length; i < op.Capacity; i++)
                {
                    peImage[op.FileOffset + i] = Nop;
                }
            }

            return true;
        }
    }
}
