using System;
using System.IO;

namespace WandEnhancer.Core.Patching.Shared
{
    /// <summary>
    /// RECONSTRUCTED - NOT THE ORIGINAL FILE. Missing from both the upstream GitLab
    /// mirror and this repo's history; rebuilt from its call sites in Enhancer.cs and
    /// StaticStrategy.cs.
    ///
    /// Confidence: HIGH on the member contracts (Apply returns bool and is checked;
    /// Remove returns void/best-effort and is called unconditionally, including as the
    /// very first step of every Patch() run and from rollback paths - so it must never
    /// throw on a pristine or already-removed executable). MEDIUM-HIGH on the
    /// implementation: it is the on-disk twin of MemoryFuseApplicator, which patches the
    /// same fuse inside a *running* process's memory instead of the file on disk.
    ///
    /// Clears (Apply) or restores (Remove) the ASAR-integrity-validation fuse directly in
    /// the target .exe on disk. This is what the Static strategy relies on instead of
    /// re-patching every new process at launch (which is what Supervised/
    /// MemoryFuseApplicator does): flip the byte once, and every future launch of that
    /// executable starts with the fuse already cleared.
    /// </summary>
    internal static class DiskFusePatch
    {
        /// <summary>Clears the fuse. Returns false if the executable has no fuse block to clear.</summary>
        public static bool Apply(string exePath, Action<string, ELogType> logger)
        {
            return SetState(exePath, ElectronFuseWire.StateRemoved, logger);
        }

        /// <summary>
        /// Restores the fuse to its shipped-enabled state. Best-effort and silent on an
        /// executable that has no fuse block (nothing to undo) so it is always safe to call,
        /// including on a pristine executable or one already restored.
        /// </summary>
        public static void Remove(string exePath, Action<string, ELogType> logger)
        {
            SetState(exePath, ElectronFuseWire.StateEnabled, logger);
        }

        private static bool SetState(string exePath, byte targetState, Action<string, ELogType> logger)
        {
            try
            {
                byte[] bytes = File.ReadAllBytes(exePath);
                int sentinelOffset = ElectronFuseWire.FindSentinelOffset(bytes);
                DebugLog.Write($"fuse {Path.GetFileName(exePath)}: size {bytes.Length}, sentinel at {sentinelOffset}, target state '{(char)targetState}'");
                if (sentinelOffset < 0)
                {
                    // No fuse block at all: a Remove() has nothing to undo (success); an
                    // Apply() has nothing it can clear (failure) - StaticStrategy throws on this.
                    return targetState != ElectronFuseWire.StateRemoved;
                }

                int stateOffset = sentinelOffset + ElectronFuseWire.StateFromSentinel;
                DebugLog.Write($"fuse {Path.GetFileName(exePath)}: state at {stateOffset} is '{(char)bytes[stateOffset]}'");
                if (bytes[stateOffset] == targetState)
                {
                    return true; // Already in the desired state; nothing to write.
                }

                using (var stream = new FileStream(exePath, FileMode.Open, FileAccess.Write, FileShare.Read))
                {
                    stream.Position = stateOffset;
                    stream.WriteByte(targetState);
                }

                logger?.Invoke(
                    $"[ENHANCER] Set ASAR integrity fuse to '{(char)targetState}' in {Path.GetFileName(exePath)}.",
                    ELogType.Info);
                return true;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                DebugLog.Write($"fuse {Path.GetFileName(exePath)}: write failed: {e.GetType().Name}: {e.Message}");
                logger?.Invoke(
                    $"[ENHANCER] Could not update the fuse in {Path.GetFileName(exePath)}: {e.Message}",
                    ELogType.Error);
                return false;
            }
        }
    }
}
