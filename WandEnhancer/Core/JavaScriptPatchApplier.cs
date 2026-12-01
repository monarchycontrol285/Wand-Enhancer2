using System;
using System.IO;
using System.Linq;
using WandEnhancer.Core.Js;
using WandEnhancer.Models;

namespace WandEnhancer.Core
{
    internal sealed class JavaScriptPatchApplier
    {
        private readonly Action<string, ELogType> _logger;

        public JavaScriptPatchApplier(Action<string, ELogType> logger)
        {
            _logger = logger;
        }

        public string Apply(string fileName, string source, EnhancerConfig.PatchEntry patch, EPatchType patchType, out bool patchApplied)
        {
            patchApplied = false;
            if ((patch.Applied && !patch.AppliesToEveryFile) || !CanSearchFile(fileName, patch))
            {
                return source;
            }

            patch.CapabilityDetected |= ContainsAny(source, patch.CapabilityHints);
            if (!ContainsAny(source, patch.SearchHints))
            {
                return source;
            }

            string label = FormatLabel(patchType, patch);
            JsEdit[] edits;
            try
            {
                edits = patch.Locate(new JsCursor(source));
            }
            catch (Exception e)
            {
                throw new Exception($"[ENHANCER] [{label}] {e.Message}. The version may not be supported.", e);
            }

            if (edits == null || edits.Length == 0)
            {
                DebugLog.Write($"patch {label}: no match in {Path.GetFileName(fileName)}");
                return source;
            }

            _logger($"[ENHANCER] [{label}] Found target in: {Path.GetFileName(fileName)}", ELogType.Info);
            DebugLog.Write($"patch {label}: {edits.Length} edit(s) in {Path.GetFileName(fileName)}");
            foreach (var edit in edits.OrderByDescending(edit => edit.Start))
            {
                source = edit.ApplyTo(source);
            }

            _logger($"[ENHANCER] [{label}] Patch applied", ELogType.Success);
            patch.Applied = true;
            patchApplied = true;
            return source;
        }

        public static string FormatLabel(EPatchType patchType, EnhancerConfig.PatchEntry patch)
        {
            return string.IsNullOrEmpty(patch.Name) ? patchType.ToString() : $"{patchType} -> {patch.Name}";
        }

        public static bool CanSearchFile(string filePath, EnhancerConfig.PatchEntry patch)
        {
            if (patch.CandidateFileNames == null || patch.CandidateFileNames.Length == 0)
            {
                return true;
            }

            string fileName = Path.GetFileName(filePath);
            return patch.CandidateFileNames.Any(candidate => fileName.Equals(candidate, StringComparison.OrdinalIgnoreCase));
        }

        private static bool ContainsAny(string source, string[] hints)
        {
            return hints != null && hints.Any(hint => source.IndexOf(hint, StringComparison.Ordinal) >= 0);
        }
    }
}
