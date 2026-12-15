using System;

namespace NexusShell.Core
{
    /// <summary>
    /// The label of a command block: its heading in the output, its screen-reader name
    /// and the "command finished" notice. A multi-line command (typed with Shift+Enter)
    /// is labelled by its first line and its line count, so the heading a screen reader
    /// reads on every jump stays one short line instead of the whole script.
    /// This file is compiled into both NexusShell.Core (tests) and NexusShell.App (linked).
    /// </summary>
    public static class CommandLabel
    {
        public static string For(string command)
        {
            string[] lines = command.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            if (lines.Length == 1) return command;

            string first = Array.Find(lines, line => !string.IsNullOrWhiteSpace(line))?.Trim() ?? string.Empty;
            return $"{first} ({lines.Length} lines)";
        }
    }
}
