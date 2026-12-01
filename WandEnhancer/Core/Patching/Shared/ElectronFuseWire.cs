using System;
using System.IO;

namespace WandEnhancer.Core.Patching.Shared
{
    /// <summary>
    /// RECONSTRUCTED - NOT THE ORIGINAL FILE. This file was missing from both the
    /// upstream GitLab mirror and this GitHub repo's history. It is rebuilt purely from
    /// how its members are called in Enhancer.cs, SupervisedStrategy.cs and
    /// MemoryFuseApplicator.cs, plus the public, MIT-licensed Electron "fuses" format
    /// (see electron/shell/common/electron_fuses.cc and the @electron/fuses package),
    /// which DeepWiki's docs for this project also describe as the mechanism being
    /// reimplemented here in managed code (the native tools/asar-fuses-bypass/fuses.c
    /// component does the identical sentinel search against a running process via a
    /// proxy version.dll; this class gives the C# strategies the same capability
    /// in-process, without that native DLL).
    ///
    /// Confidence: HIGH on the member contracts (every signature is pinned down by its
    /// call sites). VERIFIED against a real Wand build (app-12.76.0\Wand.exe): the 32-byte
    /// sentinel is present, followed by version 0x01, wire length 0x09, and fuse-state
    /// bytes starting at offset 34, with index 4 (ASAR integrity) = '1' (enabled). So the
    /// constants below match the binary.
    ///
    /// Locates Electron's "fuse wire": a sentinel-delimited block of feature-flag bytes
    /// baked into the Electron main executable at build time. Finding it lets the
    /// strategies flip the ASAR-integrity-validation fuse without needing Electron's
    /// own (unavailable, since this isn't a packaged Electron app) fuses CLI.
    /// </summary>
    internal static class ElectronFuseWire
    {
        // Electron's own fuse-wire sentinel. This exact 32-byte ASCII string is public:
        // it ships inside every Electron build and is what @electron/fuses searches for.
        private static readonly byte[] Sentinel =
            System.Text.Encoding.ASCII.GetBytes("dL7pKGdnNz796PbbjQWNKmHXBZaB9tsX");

        private const int VersionOffset = 32;    // 1 byte: fuse schema version
        private const int WireLengthOffset = 33; // 1 byte: number of fuse-state bytes that follow
        private const int FuseBytesOffset = 34;  // first fuse-state byte

        // ElectronFuseV1.EnableEmbeddedAsarIntegrityValidation - DeepWiki's docs for this
        // project name the same index (4) for FUSE_ASAR_INTEGRITY_VALIDATION.
        private const int AsarIntegrityFuseIndex = 4;
        private const byte ExpectedVersion = 1;
        private const int MinWireLength = AsarIntegrityFuseIndex + 1;

        /// <summary>Offset of the ASAR-integrity state byte, measured from the start of the sentinel.</summary>
        public const int StateFromSentinel = FuseBytesOffset + AsarIntegrityFuseIndex;

        /// <summary>Bytes that make up one verifiable block: sentinel + version + wire length + the state byte.</summary>
        public const int MatchLength = StateFromSentinel + 1;

        public const byte StateEnabled = (byte)'1';
        public const byte StateDisabled = (byte)'0';
        public const byte StateRemoved = (byte)'r';

        /// <summary>
        /// Scans <paramref name="exePath"/> for the fuse wire and returns the RVA of the
        /// ASAR-integrity state byte, or -1 if the executable has no recognisable fuse block
        /// (e.g. an Electron build old enough to predate fuses, or one built without them).
        /// </summary>
        public static long FindStateRva(string exePath)
        {
            byte[] bytes = File.ReadAllBytes(exePath);
            int sentinelOffset = FindSentinelOffset(bytes);
            if (sentinelOffset < 0)
            {
                return -1;
            }

            using (var stream = new MemoryStream(bytes, writable: false))
            {
                return PeImage.FileOffsetToRva(stream, sentinelOffset + StateFromSentinel);
            }
        }

        /// <summary>
        /// Locates the sentinel inside an already-loaded byte buffer (the executable on disk,
        /// or a block copied out of a live process). Shared by <see cref="FindStateRva"/> and
        /// by DiskFusePatch, which patches the file directly and has no use for an RVA.
        /// </summary>
        public static int FindSentinelOffset(byte[] bytes)
        {
            int limit = bytes.Length - MatchLength;
            for (int i = 0; i <= limit; i++)
            {
                if (BlockLooksValid(bytes, i))
                {
                    return i;
                }
            }

            return -1;
        }

        /// <summary>
        /// True if <paramref name="buffer"/> at <paramref name="offset"/> begins with the
        /// sentinel and is followed by a version/length pair consistent with a real fuse
        /// wire. Re-checked against live process memory before every write so a stale RVA
        /// (wrong module, ASLR relocation, a changed build) can never corrupt memory that
        /// merely happens to sit where the fuse used to be.
        /// </summary>
        public static bool BlockLooksValid(byte[] buffer, int offset)
        {
            if (offset < 0 || offset + MatchLength > buffer.Length)
            {
                return false;
            }

            for (int i = 0; i < Sentinel.Length; i++)
            {
                if (buffer[offset + i] != Sentinel[i])
                {
                    return false;
                }
            }

            return buffer[offset + VersionOffset] == ExpectedVersion
                   && buffer[offset + WireLengthOffset] >= MinWireLength;
        }
    }
}
