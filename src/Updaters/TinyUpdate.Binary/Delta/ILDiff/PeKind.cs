namespace TinyUpdate.Binary.Delta.ILDiff
{
    /// <summary>
    /// Coarse PE classification used to gate Option D Create/Apply.
    /// Only <see cref="ManagedIlOnly"/> is eligible for <c>.ildiff</c>.
    /// </summary>
    public enum PeKind
    {
        NotPe,
        NativeOrUnmanaged,
        ManagedIlOnly,
        MixedMode,
        ReadyToRun,
    }
}
