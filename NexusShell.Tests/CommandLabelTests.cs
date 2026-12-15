using NexusShell.Core;

namespace NexusShell.Tests
{
    public class CommandLabelTests
    {
        [Theory]
        [InlineData("git status")]
        [InlineData("")]
        public void SingleLine_IsTheCommandItself(string command)
            => Assert.Equal(command, CommandLabel.For(command));

        [Theory]
        [InlineData("echo one\r\necho two")]
        [InlineData("echo one\necho two")]
        [InlineData("echo one\recho two")]
        public void MultiLine_IsTheFirstLineAndTheCount_ForEveryLineBreak(string command)
            => Assert.Equal("echo one (2 lines)", CommandLabel.For(command));

        [Fact]
        public void MultiLine_SkipsLeadingBlankLines_AndCountsAllLines()
            => Assert.Equal("cd C:\\temp (4 lines)", CommandLabel.For("\r\n  cd C:\\temp  \r\n\r\ndir"));
    }
}
