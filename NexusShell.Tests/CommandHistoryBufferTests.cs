using NexusShell.Core;

namespace NexusShell.Tests
{
    /// <summary>
    /// Up / Down history in the command box: browsing order, and that whatever the box
    /// holds (a draft, a multi-line command built with Shift+Enter, an edited recall, text
    /// typed in another tab) is never lost.
    /// </summary>
    public class CommandHistoryBufferTests
    {
        private static CommandHistoryBuffer With(params string[] commands)
        {
            var buffer = new CommandHistoryBuffer();
            foreach (var command in commands) buffer.Add(command);
            return buffer;
        }

        private static CommandHistoryBrowser Browse(params string[] commands)
            => new CommandHistoryBrowser(With(commands).Entries);

        // ── store ────────────────────────────────────────────────────────────

        [Theory]
        [InlineData("")]
        [InlineData("   ")]
        public void Add_SkipsBlankCommands(string blank)
        {
            var buffer = With("one");
            buffer.Add(blank);

            Assert.Equal(new[] { "one" }, buffer.Entries);
        }

        [Fact]
        public void Add_SkipsAnImmediateRepeat_ButKeepsAnEarlierOne()
            => Assert.Equal(new[] { "one", "two", "one" }, With("one", "one", "two", "one").Entries);

        // ── browsing ─────────────────────────────────────────────────────────

        [Fact]
        public void Previous_WalksBackFromTheNewest_AndStopsAtTheOldest()
        {
            var history = Browse("one", "two", "three");

            Assert.Equal("three", history.Previous(""));
            Assert.Equal("two", history.Previous("three"));
            Assert.Equal("one", history.Previous("two"));
            Assert.Null(history.Previous("one"));
        }

        [Fact]
        public void Next_PastTheNewest_RestoresTheDraft()
        {
            var history = Browse("one", "two");
            const string draft = "echo a\r\necho b";

            Assert.Equal("two", history.Previous(draft));
            Assert.Equal("one", history.Previous("two"));
            Assert.Equal("two", history.Next("one"));
            Assert.Equal(draft, history.Next("two"));
            Assert.False(history.IsBrowsing);
        }

        [Fact]
        public void Next_WhenNotBrowsing_LeavesTheBoxAlone()
        {
            var history = Browse("one");

            Assert.Null(history.Next("typed"));
            Assert.False(history.IsBrowsing);
        }

        [Fact]
        public void Previous_OnEmptyHistory_ReturnsNull()
            => Assert.Null(Browse().Previous("typed"));

        [Fact]
        public void Reset_EndsBrowsing_AndForgetsTheDraft()
        {
            var history = Browse("one");
            history.Previous("draft");

            history.Reset();

            Assert.False(history.IsBrowsing);
            Assert.Null(history.Next("one"));
        }

        // ── the box's text is never lost ─────────────────────────────────────

        [Fact]
        public void Previous_AfterEditingTheRecalledCommand_KeepsTheEditAsTheDraft()
        {
            var history = Browse("one", "two");
            history.Previous("old draft");                  // shows "two"

            Assert.Equal("two", history.Previous("two edited"));
            Assert.Equal("two edited", history.Next("two"));
        }

        [Fact]
        public void Next_AfterEditingTheRecalledCommand_LeavesTheEditAlone()
        {
            var history = Browse("one", "two");
            history.Previous("draft");                      // shows "two"

            Assert.Null(history.Next("cleared and retyped\r\nsecond line"));
            Assert.False(history.IsBrowsing);
        }

        [Fact]
        public void EachBrowser_KeepsItsOwnPositionAndDraft()
        {
            var shared = With("one", "two");
            var tab1 = new CommandHistoryBrowser(shared.Entries);
            var tab2 = new CommandHistoryBrowser(shared.Entries);

            tab1.Previous("tab 1 draft");                   // tab 1 shows "two"
            Assert.Null(tab2.Next("tab 2 draft"));          // tab 2 is not browsing
            Assert.Equal("two", tab2.Previous("tab 2 draft"));
            Assert.Equal("tab 2 draft", tab2.Next("two"));
            Assert.Equal("tab 1 draft", tab1.Next("two"));
        }

        [Fact]
        public void CommandsSentWhileBrowsing_AreReachedBeforeTheDraft()
        {
            var shared = With("one");
            var history = new CommandHistoryBrowser(shared.Entries);
            history.Previous("draft");                      // shows "one"

            shared.Add("two");                              // sent from another tab

            Assert.Equal("two", history.Next("one"));
            Assert.Equal("draft", history.Next("two"));
        }
    }
}
