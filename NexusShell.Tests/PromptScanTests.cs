using NexusShell.Core;

namespace NexusShell.Tests
{
    /// <summary>
    /// Pins today's behaviour of the prompt-recognition helpers that decide when a
    /// running command has finished. These tests describe what the code does now,
    /// including one known false positive; they are not a wish list.
    /// </summary>
    public class PromptScanTests
    {
        // ── LooksLikePrompt: Windows / PowerShell prompts ─────────────────────

        [Theory]
        [InlineData(@"PS C:\Users\mo> ")]
        [InlineData(@"PS C:\Users\mo>")]
        [InlineData(@"C:\Windows\System32>")]
        [InlineData(@"C:\>")]
        [InlineData("PS>")]
        [InlineData(@"(venv) PS D:\dev\NexusShell> ")]
        public void LooksLikePrompt_WindowsPrompts_AreRecognised(string tail)
            => Assert.True(PromptScan.LooksLikePrompt(tail));

        // ── LooksLikePrompt: POSIX prompts ───────────────────────────────────

        [Theory]
        [InlineData("mo@box:~$ ")]
        [InlineData("mo@box:/var/log# ")]
        [InlineData("root@box:/# ")]
        [InlineData("[mo@box ~]$ ")]
        public void LooksLikePrompt_PosixPrompts_AreRecognised(string tail)
            => Assert.True(PromptScan.LooksLikePrompt(tail));

        [Fact]
        public void LooksLikePrompt_PromptAfterProgramOutput_IsRecognised()
            => Assert.True(PromptScan.LooksLikePrompt("Compiling...\r\nBuild succeeded.\r\nPS C:\\src> "));

        [Fact]
        public void LooksLikePrompt_SplitChunk_FirstHalfWithoutGreaterThan_IsNotAPrompt()
            => Assert.False(PromptScan.LooksLikePrompt(@"C:\Users\mo\proj"));

        [Fact]
        public void LooksLikePrompt_SplitChunk_CompletedWithGreaterThan_IsAPrompt()
            => Assert.True(PromptScan.LooksLikePrompt(@"C:\Users\mo\proj>"));

        // ── LooksLikePrompt: must not match ──────────────────────────────────

        [Theory]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData("hello world")]
        [InlineData("Build succeeded. 0 Error(s)")]
        [InlineData("Do you want to continue? [Y/n]")]
        [InlineData("value => 5>")]
        [InlineData("a -> b>")]
        [InlineData(@"C:\path\file.txt")]
        public void LooksLikePrompt_NonPrompts_AreRejected(string tail)
            => Assert.False(PromptScan.LooksLikePrompt(tail));

        [Fact]
        public void LooksLikePrompt_Null_IsRejected()
            => Assert.False(PromptScan.LooksLikePrompt(null));

        // ── LooksLikePrompt: the '>' fallback rule ───────────────────────────
        // A line ending in '>' that the prompt regex misses only counts when the tail
        // has a drive path or a "PS " marker, the line is shorter than 150 characters,
        // and the line contains no '<', '=>' or '->'.

        [Fact]
        public void LooksLikePrompt_PsMarkerFallback_IsRecognised()
            => Assert.True(PromptScan.LooksLikePrompt("PS foo>"));

        [Theory]
        [InlineData("PS a => b>")]
        [InlineData("PS a -> b>")]
        [InlineData("PS <tag>")]
        public void LooksLikePrompt_PsMarkerFallback_RejectsArrowsAndAngleBrackets(string tail)
            => Assert.False(PromptScan.LooksLikePrompt(tail));

        [Fact]
        public void LooksLikePrompt_PsMarkerFallback_RejectsLinesOf150CharsOrMore()
            => Assert.False(PromptScan.LooksLikePrompt("PS " + new string('x', 150) + ">"));

        // ── LooksLikePrompt: the POSIX sigil rule ────────────────────────────
        // Last char '$', '#' or '%', and the char before it is space, '~', '/', ')',
        // ']' or a letter/digit.

        [Theory]
        [InlineData("$")]
        [InlineData("cost:-$")]
        [InlineData("total.#")]
        public void LooksLikePrompt_SigilWithoutPlausiblePrefix_IsRejected(string tail)
            => Assert.False(PromptScan.LooksLikePrompt(tail));

        [Fact]
        public void LooksLikePrompt_KnownFalsePositive_ProgressPercentCountsAsPrompt()
        {
            // Known issue, deliberately NOT fixed here: a progress line ending in a digit
            // followed by '%' satisfies the POSIX rule. Changing the heuristic is a
            // one-line change, left for the owner to decide after testing on Windows.
            Assert.True(PromptScan.LooksLikePrompt("Downloading... 100%"));
        }

        // ── StripForPromptScan ───────────────────────────────────────────────

        [Fact]
        public void Strip_RemovesCsiColourSequences()
            => Assert.Equal(@"PS C:\Users\mo> ",
                PromptScan.StripForPromptScan("\u001b[1;32mPS C:\\Users\\mo>\u001b[0m "));

        [Fact]
        public void Strip_RemovesControlCharacters_KeepsTabCrLf()
            => Assert.Equal("line1\r\n\tline2",
                PromptScan.StripForPromptScan("line1\u0007\r\n\tline2\u0000"));

        [Fact]
        public void Strip_RemovesOscTerminatedByBel()
            => Assert.Equal(@"PS C:\> ",
                PromptScan.StripForPromptScan("\u001b]0;window title\u0007PS C:\\> "));

        [Fact]
        public void Strip_RemovesOscTerminatedByStringTerminator()
            => Assert.Equal("done",
                PromptScan.StripForPromptScan("\u001b]2;title\u001b\\done"));

        [Fact]
        public void Strip_RemovesTwoCharacterEscapes()
            => Assert.Equal("text", PromptScan.StripForPromptScan("\u001bDte\u001bMxt"));

        [Fact]
        public void Strip_RemovesPrivateModeCsi()
            => Assert.Equal("hidden", PromptScan.StripForPromptScan("\u001b[?25lhidden\u001b[?25h"));

        [Fact]
        public void Strip_RemovesDel()
            => Assert.Equal("ab", PromptScan.StripForPromptScan("a\u007fb"));

        [Fact]
        public void Strip_LeavesPlainTextUnchanged()
            => Assert.Equal("mo@box:~$ ls -la", PromptScan.StripForPromptScan("mo@box:~$ ls -la"));

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        public void Strip_NullOrEmpty_ReturnsEmpty(string? input)
            => Assert.Equal(string.Empty, PromptScan.StripForPromptScan(input));

        // ── GetModifiedArgsForCmd ────────────────────────────────────────────

        [Theory]
        [InlineData("", @"C:\work", "/K \"@cd /d \"C:\\work\"\"")]
        [InlineData("   ", @"D:\dev", "/K \"@cd /d \"D:\\dev\"\"")]
        [InlineData("/K", @"C:\work", "/K \"@cd /d \"C:\\work\"\"")]
        [InlineData("/K \"echo hi\"", @"C:\work", "/K \"@cd /d \"C:\\work\" && echo hi\"")]
        [InlineData("/K echo hi", @"C:\work", "/K \"@cd /d \"C:\\work\" && echo hi\"")]
        [InlineData("/Q /K dir", @"C:\work", "/Q /K \"@cd /d \"C:\\work\" && dir\"")]
        [InlineData("/k", @"C:\work", "/K \"@cd /d \"C:\\work\"\"")]
        [InlineData("/c something", @"C:\work", "/c something /K \"@cd /d \"C:\\work\"\"")]
        public void GetModifiedArgsForCmd_ProducesExpectedArguments(string args, string dir, string expected)
            => Assert.Equal(expected, PromptScan.GetModifiedArgsForCmd(args, dir));

        [Fact]
        public void GetModifiedArgsForCmd_NullArgs_TreatedAsEmpty()
            => Assert.Equal("/K \"@cd /d \"C:\\work\"\"", PromptScan.GetModifiedArgsForCmd(null, @"C:\work"));
    }
}
