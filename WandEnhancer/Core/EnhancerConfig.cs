using System;
using System.Collections.Generic;
using WandEnhancer.Core.Js;
using WandEnhancer.Models;

namespace WandEnhancer.Core
{
    /// <summary>
    /// RECONSTRUCTED v2 - NOT THE ORIGINAL FILE. Still missing from the upstream repo.
    ///
    /// v2 replaces guessed anchors with ones verified against a real installed build
    /// (Wand app-12.76.0, resources/app.asar extracted to index.js and the renderer bundles):
    ///   - ACTION_CHECK_FOR_UPDATE handler, in index.js:
    ///       registerHandler("ACTION_CHECK_FOR_UPDATE",(e=>expectUpdateFeedUrl(e,(e=>checkForUpdate(e)))))
    ///   - Electron startup, in index.js:  Qt.whenReady().then(run)
    ///   - Account reducer, in app-6f178a3f.*.bundle.js:  const m="ACTION_SET_ACCOUNT";function p(t,e){return{...t,account:e}}
    /// The payload JS (Patches/*.js) is the upstream author's own code and is loaded unchanged.
    ///
    /// NOT verified: anything marked ANCHOR UNKNOWN, and the remote-bridge renderer entries
    /// (their anchors depend on the trainer/renderer bundle, which I have not traced). Nothing
    /// here has been compiled or run through the patcher yet.
    /// </summary>
    internal static class EnhancerConfig
    {
        /// <summary>Fresh table per call: PatchEntry.Applied is mutated during a run.</summary>
        public static Dictionary<EPatchType, PatchEntry[]> GetInstance()
        {
            return new Dictionary<EPatchType, PatchEntry[]>
            {
                [EPatchType.ActivatePro] = new[]
                {
                    new PatchEntry
                    {
                        Name = "account-subscription-state",
                        // Pro mode is unlocked for everyone per the Wand closure statement (15 March 2024).
                        // The subscription check is copied into several bundles (a helper that is
                        // "!!e?.subscription", selectors, and methods returning "!!this.account?.subscription"),
                        // so this patch applies to every bundle that has one.
                        AppliesToEveryFile = true,
                        SearchHints = new[] { "?.subscription" },
                        Locate = cursor =>
                        {
                            const string subscription = "?.subscription";
                            string text = cursor.Text;
                            var edits = new System.Collections.Generic.List<JsEdit>();
                            for (int at = cursor.IndexOf(subscription); at >= 0; at = cursor.IndexOf(subscription, at + 1))
                            {
                                // Walk back over the account expression (e.g. "this.host?.account" or "e.account").
                                int q = at - 1;
                                while (q >= 0 && (char.IsLetterOrDigit(text[q]) || text[q] == '_' || text[q] == '$' || text[q] == '.' || text[q] == '?'))
                                {
                                    q--;
                                }

                                // The check is a double negation: "!!<expr>?.subscription".
                                if (q < 1 || text[q] != '!' || text[q - 1] != '!')
                                {
                                    continue; // a plain property read, not the check
                                }

                                int start = q - 1;
                                int end = at + subscription.Length;

                                // Making the check true must not expose a null subscription. If the same
                                // code reads a field of the subscription without a guard ("subscription.gift"),
                                // changing the check crashes startup, so this site is left as it is.
                                int lookAhead = Math.Min(120, text.Length - end);
                                if (lookAhead > 0 && text.IndexOf("subscription.", end, lookAhead, StringComparison.Ordinal) >= 0)
                                {
                                    DebugLog.Write($"Pro patch skipped a site that reads subscription fields at {start}");
                                    continue;
                                }
                                edits.Add(new JsEdit(start, end, "(console.log(\"[WandEnhancer] Pro check: true\"),!0)"));
                            }

                            return edits.Count == 0 ? null : edits.ToArray();
                        }
                    },
                    new PatchEntry
                    {
                        Name = "time-limit-off",
                        // Verified in app-c6988108: the free daily timer runs only when
                        // isEnabledForUser && !account.subscription. Pro accounts do not get the timer,
                        // so the getter is set to false for everyone.
                        CapabilityHints = new[] { "modTimeLimit" },
                        SearchHints = new[] { "get isEnabled(){return this.isEnabledForUser&&!this.account?.subscription}" },
                        Locate = cursor =>
                        {
                            const string gate = "get isEnabled(){return this.isEnabledForUser&&!this.account?.subscription}";
                            int at = cursor.IndexOf(gate);
                            if (at < 0)
                            {
                                return null;
                            }

                            return new[] { new JsEdit(at, at + gate.Length, "get isEnabled(){return false}") };
                        }
                    },
                    new PatchEntry
                    {
                        Name = "pro-object-check",
                        // Some builds check Pro as: "object"==typeof X.subscription&&null!==X.subscription.
                        // Replaced with true, the same as the other Pro checks.
                        AppliesToEveryFile = true,
                        CapabilityHints = new[] { "\"object\"==typeof " },
                        SearchHints = new[] { "\"object\"==typeof " },
                        Locate = cursor =>
                        {
                            const string prefix = "\"object\"==typeof ";
                            const string joiner = "&&null!==";
                            string text = cursor.Text;
                            var edits = new System.Collections.Generic.List<JsEdit>();
                            for (int at = cursor.IndexOf(prefix); at >= 0; at = cursor.IndexOf(prefix, at + 1))
                            {
                                int chainStart = at + prefix.Length;
                                int joinAt = cursor.IndexOf(joiner, chainStart);
                                if (joinAt < 0 || joinAt - chainStart > 120)
                                {
                                    continue;
                                }

                                string chain = text.Substring(chainStart, joinAt - chainStart);
                                if (!chain.EndsWith(".subscription", StringComparison.Ordinal) &&
                                    !chain.EndsWith("?.subscription", StringComparison.Ordinal))
                                {
                                    continue; // not the subscription check
                                }

                                int repeatStart = joinAt + joiner.Length;
                                if (string.CompareOrdinal(text, repeatStart, chain, 0, chain.Length) != 0)
                                {
                                    continue;
                                }

                                int end = repeatStart + chain.Length;
                                edits.Add(new JsEdit(at, end, "(console.log(\"[WandEnhancer] Pro check: true\"),!0)"));
                            }

                            return edits.Count == 0 ? null : edits.ToArray();
                        }
                    }
                },

                [EPatchType.DisableUpdates] = new[]
                {
                    new PatchEntry
                    {
                        Name = "disable-updates",
                        CandidateFileNames = new[] { "index.js" },
                        SearchHints = new[] { "ACTION_CHECK_FOR_UPDATE" },
                        Locate = cursor =>
                        {
                            // Verified: (e=>expectUpdateFeedUrl(e,(e=>checkForUpdate(e))))
                            // Result after edit matches disable-updates.js: (e=>expectUpdateFeedUrl(e,(e=>null)))
                            int anchor = cursor.IndexOf("\"ACTION_CHECK_FOR_UPDATE\"");
                            if (anchor < 0)
                            {
                                return null; // not this file
                            }

                            // Handler shape: (e=>expectUpdateFeedUrl(e,(e=>BODY))). Only the channel name is
                            // a stable anchor, so the function names are not used: find the inner arrow after
                            // the channel and replace its body with null, keeping the wrapper.
                            int outerArrow = cursor.IndexOf("=>", anchor);
                            int innerArrow = outerArrow < 0 ? -1 : cursor.IndexOf("=>", outerArrow + 2);
                            if (innerArrow < 0 || innerArrow - anchor > 160)
                            {
                                throw new Exception("ACTION_CHECK_FOR_UPDATE handler has a different shape");
                            }

                            int open = cursor.EnclosingOpener(innerArrow, '(');
                            int close = open < 0 ? -1 : cursor.MatchClose(open);
                            if (close < 0 || close < innerArrow)
                            {
                                throw new Exception("ACTION_CHECK_FOR_UPDATE inner handler is not closed");
                            }

                            return new[] { new JsEdit(innerArrow + 2, close, "null") };
                        }
                    }
                },

                [EPatchType.DevToolsOnF12] = new[]
                {
                    new PatchEntry
                    {
                        Name = "devtools-f12",
                        CandidateFileNames = new[] { "index.js" },
                        SearchHints = new[] { "whenReady().then(run)" },
                        Locate = cursor =>
                        {
                            // Verified: Qt.whenReady().then(run). Insert "Qt.on(...)," before it,
                            // so the comma operator keeps the surrounding expression valid.
                            const string anchorText = "whenReady().then(run)";
                            int anchor = cursor.IndexOf(anchorText);
                            if (anchor < 0)
                            {
                                return null;
                            }

                            string app = cursor.NameBefore(anchor - 1); // "Qt" in Qt.whenReady
                            if (string.IsNullOrEmpty(app))
                            {
                                throw new Exception("whenReady() is not preceded by an app object");
                            }

                            int statementStart = anchor - app.Length - 1;
                            string payload = PatchPayload.Load("devtools-f12", "app", app);
                            return new[] { new JsEdit(statementStart, statementStart, payload) };
                        }
                    }
                },

                [EPatchType.RemoteWebPanelPreview] = new[]
                {
                    new PatchEntry
                    {
                        Name = "remote-bridge-boot",
                        CandidateFileNames = new[] { "index.js" },
                        SearchHints = new[] { "whenReady().then(run)" },
                        Locate = cursor =>
                        {
                            // Verified anchor. The boot payload replaces the whole startup statement,
                            // so it must run after DevToolsOnF12 has inserted its own expression.
                            const string anchorText = "whenReady().then(run)";
                            int anchor = cursor.IndexOf(anchorText);
                            if (anchor < 0)
                            {
                                return null;
                            }

                            string app = cursor.NameBefore(anchor - 1);
                            if (string.IsNullOrEmpty(app))
                            {
                                throw new Exception("whenReady() is not preceded by an app object");
                            }

                            int start = anchor - app.Length - 1;
                            int end = anchor + anchorText.Length;
                            string payload = PatchPayload.Load("remote-bridge-boot", "app", app);
                            return new[] { new JsEdit(start, end, payload) };
                        }
                    },
                    new PatchEntry
                    {
                        Name = "remote-bridge-renderer",
                        SearchHints = new[] { "Attempted to start a trainer when one is already running." },
                        Locate = cursor =>
                        {
                            // Verified in app-d4597fad: the launcher class sets this.trainer after
                            // this.#m.make(...), and launch(e) receives the trainer info as e.info.
                            // Source 3 is kL.Remote (e[e.Remote=3] in app-bbe2e206).
                            // Anchored on the error text, then the enclosing launch() body, so minifier
                            // renames and spacing do not matter.
                            int anchor = cursor.IndexOf("Attempted to start a trainer when one is already running.");
                            if (anchor < 0)
                            {
                                return null;
                            }

                            var launch = cursor.EnclosingFunction(anchor);
                            if (launch == null || launch.Name != "launch")
                            {
                                throw new Exception("trainer-start guard is not inside launch()");
                            }

                            int insertAt = launch.BodyOpen + 1;
                            string payload = PatchPayload.Load("remote-bridge-renderer",
                                "trainer", "trainer",
                                "remoteSource", "3",
                                "trainerInfo", "e.info");
                            return new[] { new JsEdit(insertAt, insertAt, payload) };
                        }
                    }
                }
            };
        }

        /// <summary>One patch within an EPatchType. Fields as in v1; see JavaScriptPatchApplier for use.</summary>
        public sealed class PatchEntry
        {
            public string Name { get; set; }
            public string[] SearchHints { get; set; }
            public string[] CapabilityHints { get; set; }
            public string[] CandidateFileNames { get; set; }
            public Func<JsCursor, JsEdit[]> Locate { get; set; }
            public bool CapabilityDetected { get; set; }
            public bool Applied { get; set; }

            /// <summary>Resolved only when the entry declared capability hints and none were seen.</summary>
            public bool IsResolved => CapabilityHints != null && CapabilityHints.Length > 0 && !CapabilityDetected;

            /// <summary>When set, the patch is applied in every bundle that matches, not only the first.</summary>
        public bool AppliesToEveryFile { get; set; }

        /// <summary>Optional patches (declared CapabilityHints) may legitimately not apply on a build without the feature.</summary>
            public bool IsOptional => CapabilityHints != null && CapabilityHints.Length > 0;
        }
    }
}
