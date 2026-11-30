using System;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Xunit;

namespace MultiTerminal.Tests
{
    /// <summary>
    /// Pins how <c>MainForm.QueueInitialPromptDelivery</c> hands a spawned helper its job (task 8b270b37):
    /// it STORES the job for the helper to collect, pushes nothing, and reports a job nobody collected.
    /// Plus one cross-file fact about <c>Terminal/terminal.html</c>'s typing queue, which still serialises
    /// every other <c>typeInput</c> (the <c>initializing...</c> banner among them).
    ///
    /// <para><b>History these facts replace.</b> The job used to be typed into the pane, where a trailing
    /// CR could become a newline in the composer. It then went over the helper's channel, where a message
    /// sent before Claude Code started listening for channel messages was dropped while the channel server
    /// answered 200. Live, Lv1x2's job went out 41ms too early. Both paths logged success.</para>
    ///
    /// <para><b>Why a source census.</b> The method is private in a WinForms form that cannot be
    /// instantiated in a test. What it decides is tested behaviourally in <see cref="SpawnJobStoreTests"/>;
    /// what only a census can see is whether this method CALLS the store, pushes nothing, and routes the
    /// give-up through the store's claim.</para>
    ///
    /// <para><b>Scoped to the METHOD, comments stripped.</b> <c>MainForm</c> has unrelated
    /// <c>DeliverViaChannel</c> and <c>TypeInput</c> callers, and this method's own doc names both push
    /// paths while explaining why they were removed.</para>
    /// </summary>
    public class SpawnJobWiringTests
    {
        [Fact]
        public void The_method_body_was_actually_located()
        {
            string body = DeliveryMethodBody();

            Assert.True(
                body.Length > 900,
                $"Extracted only {body.Length} chars for QueueInitialPromptDelivery. The method was "
                + "renamed or the brace matching broke; every other fact in this file is now vacuous.");
        }

        /// <summary>
        /// ⚠️ The job is STORED and nothing in this method pushes it. The store call is asserted in the same
        /// fact as the absences: without it, a slicing bug returning the wrong region would satisfy every
        /// <c>DoesNotContain</c> and prove nothing.
        /// </summary>
        [Fact]
        public void The_job_is_stored_for_collection_and_never_pushed()
        {
            string body = DeliveryMethodBody();

            Assert.Contains("jobs.TryAdd(docId,", body, StringComparison.Ordinal);
            Assert.DoesNotContain("DeliverViaChannel", body, StringComparison.Ordinal);
            Assert.DoesNotContain("TypeInput", body, StringComparison.Ordinal);
            Assert.DoesNotContain("InjectInput", body, StringComparison.Ordinal);
            Assert.DoesNotContain("TerminalRegistered", body, StringComparison.Ordinal);
        }

        /// <summary>
        /// A job MT could not store is reported, not dropped: the spawner was told the job travels with the
        /// spawn. The report must be the first statement of the branch taken when <c>TryAdd</c> fails.
        /// </summary>
        [Fact]
        public void A_job_that_cannot_be_stored_is_reported()
        {
            string body = DeliveryMethodBody();

            Assert.Matches(
                new Regex(@"if\s*\(\s*!jobs\.TryAdd\(docId,[^;]*?\)\)\s*\{\s*ReportUndeliveredSpawnJob\(", RegexOptions.Singleline),
                body);
        }

        /// <summary>
        /// ⚠️ The give-up goes through the store's claim, keyed on the pane's DOCID, and reports only when
        /// the claim succeeds. Without the claim, a job the helper already collected would still produce a
        /// <c>spawn_failed</c>, which is a false failure, the mirror image of this ticket's false success.
        /// Keyed on the docId because a display name is not an identity here (task c28e6177).
        /// </summary>
        [Fact]
        public void The_give_up_reports_only_an_uncollected_job_claimed_by_docId()
        {
            string body = DeliveryMethodBody();

            Assert.Contains("giveUpMs", body, StringComparison.Ordinal);
            Assert.Matches(
                new Regex(@"if\s*\(\s*!jobs\.TryClaimGiveUpReport\(docId\)\s*\)\s*return;\s*ReportUndeliveredSpawnJob\(", RegexOptions.Singleline),
                body);
            Assert.DoesNotContain("TryClaimGiveUpReport(agentName", body, StringComparison.Ordinal);
        }

        /// <summary>
        /// ⚠️ NO SUCCESS-SHAPED LOG IN THIS METHOD. The line that opened this ticket, and then the channel
        /// path's "accepted by its channel", both announced a delivery nothing had confirmed. Here the only
        /// Info line is the attempt ("outcome to follow"). The receipt is logged by the collection handler,
        /// because only a collection proves the job reached the helper.
        /// </summary>
        [Fact]
        public void The_method_logs_an_attempt_and_never_a_delivery()
        {
            string body = DeliveryMethodBody();

            var infos = Regex.Matches(body, @"_debugLogService\?\.Info\(([^;]*)\);", RegexOptions.Singleline);
            Assert.True(infos.Count >= 1, "The method logs no attempt at all.");
            foreach (Match info in infos)
            {
                Assert.Contains("outcome to follow", info.Groups[1].Value, StringComparison.Ordinal);
            }
        }

        /// <summary>
        /// The receipt handler is subscribed exactly once. Unsubscribed, a collected job leaves no trace in
        /// the log and a live check has nothing to read; subscribed twice, every job logs two receipts.
        /// </summary>
        [Fact]
        public void The_collection_receipt_is_subscribed_exactly_once()
        {
            string src = ReadMainFormStripped();

            Assert.Single(Regex.Matches(src, @"SpawnService\.Jobs\.Collected\s*\+=\s*OnSpawnJobCollected"));
            Assert.Contains("private void OnSpawnJobCollected(", src, StringComparison.Ordinal);
        }

        /// <summary>
        /// A collection after the spawn_failed report sends the spawner a correction, inside the late
        /// branch only (ticket 83787aab). Without it a spawner that trusted the report re-sends the job
        /// and the helper does it twice; outside the branch, every on-time collect would send one too.
        /// Both notices go through the same inbox writer, so the correction reaches whoever the report did.
        /// </summary>
        [Fact]
        public void A_late_collection_corrects_the_spawn_failed_report_and_an_on_time_one_does_not()
        {
            string src = ReadMainFormStripped();

            // The collecting REST thread only schedules the work; the lock and the writes run off it.
            Assert.Matches(new Regex(@"Task\.Run\(\(\)\s*=>\s*HandleSpawnJobCollected\(entry,\s*seconds\)\)"), MethodBody(src, "private void OnSpawnJobCollected("));

            string body = MethodBody(src, "private void HandleSpawnJobCollected(");

            // The LAST "if (late)": the first is inside the lock and only picks up the recipients.
            int branch = body.LastIndexOf("if (late)", StringComparison.Ordinal);
            Assert.True(branch >= 0, "HandleSpawnJobCollected no longer has its late branch.");
            int open = body.IndexOf('{', branch);
            string lateBranch = BraceBody(body, open);
            string rest = body[(open + lateBranch.Length)..];

            // The correction goes to the recipients the report recorded.
            Assert.Matches(new Regex(@"WriteSpawnJobInbox\([^;]*""spawn_job_collected_late""[^;]*,\s*reached\);", RegexOptions.Singleline), lateBranch);
            Assert.DoesNotContain("WriteSpawnJobInbox(", rest, StringComparison.Ordinal);

            string report = MethodBody(src, "private void ReportUndeliveredSpawnJob(");
            Assert.Matches(new Regex(@"var reached = WriteSpawnJobInbox\([^;]*""spawn_failed""", RegexOptions.Singleline), report);
            Assert.Matches(new Regex(@"_spawnFailedRecipients\[docId\]\s*=\s*reached"), report);
        }

        /// <summary>
        /// The report's claim-and-write and the correction's check run under the same per-job lock
        /// (ticket 83787aab, pipeline Run 1: Codex). Without it a collection between the claim and the
        /// write sends the correction BEFORE the report it corrects, or finds no recorded recipients.
        /// </summary>
        [Fact]
        public void The_report_and_its_correction_share_one_lock_per_job()
        {
            string src = ReadMainFormStripped();

            Assert.Matches(new Regex(@"lock\s*\(\s*entry\s*\)\s*\{\s*if\s*\(\s*!jobs\.TryClaimGiveUpReport\(docId\)\s*\)\s*return;\s*ReportUndeliveredSpawnJob\([^;]*docId\);\s*\}", RegexOptions.Singleline), DeliveryMethodBody());
            Assert.Matches(
                new Regex(@"lock\s*\(\s*entry\s*\)\s*\{\s*late\s*=\s*entry\.GiveUpReported;\s*if\s*\(\s*late\s*\)\s*_spawnFailedRecipients\.TryRemove\(entry\.DocId,\s*out reached\);\s*\}"),
                MethodBody(src, "private void HandleSpawnJobCollected("));
        }

        /// <summary>
        /// A late session start (ticket 83787aab) types only for a spawned helper whose job is still
        /// waiting, checked before AND after the settle delay; the banner path and the /new-project
        /// onboarding do not handle it (pipeline Run 2, Codex: a late start may follow a turn already begun).
        /// </summary>
        [Fact]
        public void A_late_session_start_types_only_for_a_helper_whose_job_is_still_waiting()
        {
            string src = ReadMainFormStripped();

            string detected = MethodBody(src, "private async void OnClaudeCodeDetected(");
            Assert.Matches(new Regex(@"if\s*\(\s*e is LateSessionStartEventArgs\s*\)\s*\{\s*await StartWaitingHelperAfterLateSessionStartAsync\(doc\);\s*return;\s*\}"), detected);

            string late = MethodBody(src, "private async Task StartWaitingHelperAfterLateSessionStartAsync(");
            int typed = late.IndexOf("doc.TypeInput(", StringComparison.Ordinal);
            int delay = late.IndexOf("await Task.Delay(", StringComparison.Ordinal);
            Assert.True(typed > 0 && delay > 0 && delay < typed, "The late-start path no longer delays before typing.");
            Assert.Contains("jobs.IsWaiting(docId)", late[..delay], StringComparison.Ordinal);
            Assert.Contains("jobs.IsWaiting(docId)", late[delay..typed], StringComparison.Ordinal);

            Assert.Matches(new Regex(@"newProjectHandler\s*=\s*async\s*\(s,\s*ev\)\s*=>\s*\{\s*if\s*\(\s*ev is LateSessionStartEventArgs\s*\)\s*return;"), src);
        }

        /// <summary>
        /// ⚠️ CROSS-FILE, and the compiler checks none of it. The typing queue lives in
        /// <c>Terminal/terminal.html</c>; the C# side cannot observe it. Two concurrent typeInput
        /// payloads used to interleave their characters into one composer and submit two garbled
        /// prompts. The <c>initializing...</c> banner that starts a spawned helper's first turn still
        /// travels this path.
        /// <para>Asserts the queue is USED, not merely defined: a handler that defines
        /// <c>enqueueTypeInput</c> and then still starts its own <c>typeNextChar()</c> chain is exactly
        /// the bug, and would pass a definition-only check.</para>
        /// </summary>
        [Fact]
        public void Terminal_html_serializes_typing_through_one_queue()
        {
            string here = Path.GetDirectoryName(ThisFile()) ?? ".";
            string path = Path.GetFullPath(Path.Combine(here, "..", "Terminal", "terminal.html"));
            Assert.True(File.Exists(path), $"Could not locate terminal.html at '{path}'.");

            string src = File.ReadAllText(path);

            Assert.Contains("function enqueueTypeInput", src, StringComparison.Ordinal);
            Assert.Contains("function drainTypeQueue", src, StringComparison.Ordinal);

            int handler = src.IndexOf("case 'typeInput':", StringComparison.Ordinal);
            Assert.True(handler >= 0, "The typeInput message handler is gone.");

            int nextCase = src.IndexOf("case '", handler + 10, StringComparison.Ordinal);
            string handlerBody = nextCase > handler ? src[handler..nextCase] : src[handler..];

            Assert.Contains("enqueueTypeInput(", handlerBody, StringComparison.Ordinal);
            Assert.DoesNotContain("typeNextChar()", handlerBody, StringComparison.Ordinal);

            // The next job may start ONLY from the previous one's completion. A drainTypeQueue call that
            // exists solely in enqueueTypeInput would let a second message run concurrently again.
            // The BODY only, found by brace matching, with // comment lines dropped. The earlier version
            // sliced 1200 chars from the signature, so it matched the signature's own "drainTypeQueue()"
            // and could never fail, and the real calls sit past 1200 chars behind long comments (code
            // review, pipeline Run 1).
            int drain = src.IndexOf("function drainTypeQueue", StringComparison.Ordinal);
            int drainOpen = src.IndexOf('{', drain);
            Assert.True(drainOpen > drain, "drainTypeQueue has no body.");
            string drainBody = string.Join(
                "\n",
                BraceBody(src, drainOpen).Split('\n').Where(l => !l.TrimStart().StartsWith("//", StringComparison.Ordinal)));
            Assert.True(drainBody.Length > 300, $"Extracted only {drainBody.Length} chars of drainTypeQueue's body.");
            Assert.Contains("drainTypeQueue()", drainBody, StringComparison.Ordinal);
        }

        [Fact]
        public void Notice_text_strips_control_and_bidi_characters_and_caps_length()
        {
            // Ticket b9e372d3: spawn_helper's names are unvalidated and reach the Owner's inbox.
            Assert.Equal("Bob evil X", MainForm.NoticeText("Bob‮evil\r\nX"));
            Assert.Equal(new string('a', 64), MainForm.NoticeText(new string('a', 100)));
            Assert.Equal("(none)", MainForm.NoticeText("​\n "));
        }

        [Fact]
        public void Spawn_notice_text_puts_every_caller_supplied_name_through_NoticeText()
        {
            string src = ReadMainFormStripped();
            string report = MethodBody(src, "private void ReportUndeliveredSpawnJob(");
            string collected = MethodBody(src, "private void HandleSpawnJobCollected(");
            string writer = MethodBody(src, "private IReadOnlyCollection<string> WriteSpawnJobInbox(");
            Assert.True(report.Length > 400 && collected.Length > 800 && writer.Length > 1500, "A method body was not extracted.");

            Assert.Contains("NoticeText(agentName)", report, StringComparison.Ordinal);
            Assert.Contains("NoticeText(spawnerName)", report, StringComparison.Ordinal);
            Assert.Contains("NoticeText(workingDir, 260)", report, StringComparison.Ordinal);
            Assert.Contains("Helper {NoticeText(entry.AgentName)} DID collect", collected, StringComparison.Ordinal);
            Assert.Contains("spawner '{NoticeText(spawnerName)}' was not a live terminal", writer, StringComparison.Ordinal);
        }

        [Fact]
        public void Only_a_registration_proved_to_be_the_panes_own_launch_counts_as_a_session_start()
        {
            // Ticket b9e372d3: the helper's own MCP registration is the statusline-independent session start.
            string body = MethodBody(ReadMainFormStripped(), "private void CommitRegistrationBinding(");
            Assert.True(body.Length > 1000, "CommitRegistrationBinding was not extracted.");

            const string call = "targetDoc.NotifyOwnProcessRegistered();";
            Assert.True(Regex.Count(body, Regex.Escape(call)) == 1, "The session-start call should appear exactly once.");

            // Only for the proven route, guarded, and after the pane mapping so a throw cannot skip it.
            Assert.Matches(new Regex(
                @"if\s*\(\s*binding\.Route\s*==\s*PaneBindingRoute\.ProvenOwnLaunch\s*\)\s*\{\s*try\s*\{\s*targetDoc\.NotifyOwnProcessRegistered\(\);\s*\}\s*catch",
                RegexOptions.Singleline), body);
            int mapped = body.IndexOf("_terminalDocMap[e.Id] = targetDoc;", StringComparison.Ordinal);
            Assert.True(mapped >= 0 && mapped < body.IndexOf(call, StringComparison.Ordinal), "The session-start call runs before the pane mapping.");
        }

        [Fact]
        public void Own_process_registration_counts_only_under_the_nonce_its_launch_began_with()
        {
            // Ticket b9e372d3 run 1 (debugger, Codex): "Launch as" pre-registers with a rotated nonce while
            // the old launch is still active; that must not reach the old launch's detector.
            string src = ReadStripped("Docking", "TerminalDocument.cs");
            string body = MethodBody(src, "public void NotifyOwnProcessRegistered(");
            Assert.True(body.Length > 150, "NotifyOwnProcessRegistered was not extracted.");
            Assert.Contains("string.Equals(_launch.LaunchNonce, _sessionStartNonce, StringComparison.Ordinal)", body, StringComparison.Ordinal);
            Assert.Matches(new Regex(@"_claudeSession\.BeginLaunch\([^;]*\);\s*_sessionStartNonce\s*=\s*_launch\.LaunchNonce;"), src);
        }

        [Fact]
        public void Late_kick_stands_down_when_the_pane_was_relaunched_or_typed_in_during_the_delay()
        {
            // Ticket b9e372d3 run 1 (Codex): a turn started during the settle delay must not get "initializing...".
            string body = MethodBody(ReadMainFormStripped(), "private async Task StartWaitingHelperAfterLateSessionStartAsync(");
            Assert.True(body.Length > 800, "StartWaitingHelperAfterLateSessionStartAsync was not extracted.");

            int delay = body.IndexOf("await Task.Delay(1500);", StringComparison.Ordinal);
            int guard = body.IndexOf("doc.LaunchGeneration != generation || (doc.Terminal?.InputCount ?? 0) != inputs", StringComparison.Ordinal);
            int type = body.IndexOf("doc.TypeInput(", StringComparison.Ordinal);
            Assert.True(delay >= 0 && delay < guard && guard < type, "The relaunch/typed-in check is not between the delay and the typing.");
            Assert.True(body.IndexOf("long generation = doc.LaunchGeneration;", StringComparison.Ordinal) is int g && g >= 0 && g < delay,
                "The launch generation is not captured before the delay.");
            Assert.True(body.IndexOf("long inputs = doc.Terminal?.InputCount ?? 0;", StringComparison.Ordinal) is int i && i >= 0 && i < delay,
                "The input count is not captured before the delay.");
        }

        [Fact]
        public void Input_count_includes_a_lone_Enter_but_not_terminal_reports()
        {
            // Ticket b9e372d3 run 2 (Codex): an injected prompt reaches the renderer only as its Enter.
            Assert.True(MultiTerminal.Controls.TerminalControl.CountsForInputCount(new byte[] { 0x0D }));
            Assert.False(MultiTerminal.Controls.TerminalControl.CountsAsUserInput(new byte[] { 0x0D }));
            Assert.True(MultiTerminal.Controls.TerminalControl.CountsForInputCount(System.Text.Encoding.ASCII.GetBytes("x")));
            Assert.False(MultiTerminal.Controls.TerminalControl.CountsForInputCount(System.Text.Encoding.ASCII.GetBytes("\u001b[I")));
            Assert.False(MultiTerminal.Controls.TerminalControl.CountsForInputCount(System.Array.Empty<byte>()));
        }

        [Fact]
        public void Input_is_counted_at_the_one_write_every_source_reaches()
        {
            // Ticket b9e372d3 run 3 (Codex): the remote console stream writes to ConPtyTerminal directly, so
            // counting in TerminalControl's callers missed it. The count lives in ConPtyTerminal.Write(byte[]).
            string src = ReadStripped("Terminal", "ConPtyTerminal.cs");
            string bytes = MethodBody(src, "public void Write(byte[] data)");
            Assert.True(bytes.Length > 200, "ConPtyTerminal.Write(byte[]) was not extracted.");
            int counted = bytes.IndexOf("if (MultiTerminal.Controls.TerminalControl.CountsForInputCount(data))", StringComparison.Ordinal);
            int written = bytes.IndexOf("_inputWriter.Write(data, 0, data.Length);", StringComparison.Ordinal);
            Assert.True(counted >= 0 && counted < written, "Input is not counted before the pipe write.");
            Assert.Matches(new Regex(@"CountsForInputCount\(data\)\)\s*Interlocked\.Increment\(ref _inputCount\);"), bytes);

            // The other entry points funnel into it, and TerminalControl only passes the count through.
            Assert.Matches(new Regex(@"public void Write\(string text\)\s*\{\s*Write\(Encoding\.UTF8\.GetBytes\(text\)\);\s*\}"), src);
            Assert.Contains("public long InputCount => _terminal?.InputCount ?? 0;", ReadStripped("Controls", "TerminalControl.cs"), StringComparison.Ordinal);
        }

        [Fact]
        public void Notice_text_cap_never_ends_on_half_a_surrogate_pair()
        {
            string cut = MainForm.NoticeText(new string('a', 63) + "\U0001F600tail");
            Assert.Equal(new string('a', 63), cut);
        }

        /// <summary>
        /// The body of <c>QueueInitialPromptDelivery</c>, comments stripped, located by brace matching
        /// from its signature.
        /// </summary>
        private static string DeliveryMethodBody()
        {
            string src = ReadMainFormStripped();

            int start = src.IndexOf("private void QueueInitialPromptDelivery", StringComparison.Ordinal);
            Assert.True(start >= 0, "QueueInitialPromptDelivery not found in MainForm.cs.");

            int open = src.IndexOf('{', start);
            Assert.True(open >= 0, "No opening brace after QueueInitialPromptDelivery's signature.");

            return BraceBody(src, open);
        }

        /// <summary>The body of the method whose signature starts with <paramref name="signature"/>.</summary>
        private static string MethodBody(string src, string signature)
        {
            int start = src.IndexOf(signature, StringComparison.Ordinal);
            Assert.True(start >= 0, $"'{signature}' not found in MainForm.cs.");
            return BraceBody(src, src.IndexOf('{', start));
        }

        /// <summary>The text from the brace at <paramref name="open"/> to its matching close, inclusive.</summary>
        private static string BraceBody(string src, int open)
        {
            int depth = 0;
            for (int i = open; i < src.Length; i++)
            {
                if (src[i] == '{') depth++;
                else if (src[i] == '}')
                {
                    depth--;
                    if (depth == 0) return src[open..(i + 1)];
                }
            }

            Assert.Fail($"Braces never balanced from offset {open}.");
            return string.Empty;
        }

        /// <summary>
        /// MainForm.cs with block and line comments removed. Stripping is load-bearing: the method's own
        /// comments name the removed push paths, so an unstripped scan would fail on prose.
        /// </summary>
        private static string ReadMainFormStripped() => ReadStripped("MainForm.cs");

        /// <summary>A repo source file (path parts under the repo root) with block and line comments removed.</summary>
        private static string ReadStripped(params string[] parts)
        {
            string here = Path.GetDirectoryName(ThisFile()) ?? ".";
            string path = Path.GetFullPath(Path.Combine(new[] { here, ".." }.Concat(parts).ToArray()));
            Assert.True(File.Exists(path), $"Could not locate {string.Join("/", parts)} at '{path}'.");

            string src = File.ReadAllText(path);
            string noBlocks = Regex.Replace(src, @"/\*.*?\*/", " ", RegexOptions.Singleline);

            return string.Join(
                "\n",
                noBlocks.Split('\n').Where(l => !l.TrimStart().StartsWith("//", StringComparison.Ordinal)));
        }

        private static string ThisFile([CallerFilePath] string p = "") => p;
    }
}
