using System;
using System.Text.RegularExpressions;

namespace NexusShell.Core
{
    /// <summary>
    /// Shell-prompt recognition and command-line helpers used by the terminal tab's
    /// completion detection. Moved verbatim out of <c>TerminalTabViewModel</c> so the
    /// behaviour can be pinned by unit tests that run without WPF.
    /// This file is compiled into both NexusShell.Core (tests) and NexusShell.App (linked).
    /// </summary>
    public static class PromptScan
    {
        /// <summary>
        /// Detects a Windows/PowerShell/CMD prompt at the end of a chunk,
        /// e.g. "PS C:\Users\mo> " or "C:\Windows\System32> " or a wrapped multi-line prompt.
        /// </summary>
        public static readonly Regex PromptDetect = new Regex(
            @"(?:(?:\([^\)]+\)\s*)?(?:PS\s+)?[A-Za-z]:\\(?:[\s\S]{0,400})|PS\s*)>\s*$",
            RegexOptions.Compiled);

        // CSI sequences, OSC sequences (terminated by BEL or ESC \) and two-character escapes.
        private static readonly Regex AnsiStripForScan = new Regex(
            @"\x1B\[[0-9;?=>]*[a-zA-Z]|\x1B\].*?(\x07|\x1B\\)|\x1B[@-Z\\-_]",
            RegexOptions.Singleline | RegexOptions.Compiled);

        // C0 controls except \t, \n, \r — plus DEL.
        private static readonly Regex CtrlStripForScan = new Regex(
            @"[\x00-\x08\x0B\x0C\x0E-\x1F\x7F]", RegexOptions.Compiled);

        /// <summary>True when the last non-blank line of <paramref name="tail"/> ends at a shell prompt.</summary>
        /// <remarks>
        /// Known false positive, deliberately left as-is: a final line ending in '%' (or '$'/'#')
        /// with a letter or digit before it — e.g. a progress line such as "100%" — is treated
        /// as a POSIX prompt.
        /// </remarks>
        public static bool LooksLikePrompt(string? tail)
        {
            if (string.IsNullOrEmpty(tail)) return false;

            string cleanTail = tail.TrimEnd();
            if (cleanTail.Length == 0) return false;

            // Authentic PowerShell / CMD prompts end with > and contain drive/path or PS marker
            if (cleanTail.EndsWith(">"))
            {
                string snippet = cleanTail.Length > 500 ? cleanTail.Substring(cleanTail.Length - 500) : cleanTail;
                if (PromptDetect.IsMatch(snippet))
                    return true;

                int lastNl = cleanTail.LastIndexOf('\n');
                string lastLine = (lastNl >= 0 ? cleanTail.Substring(lastNl + 1) : cleanTail).Trim();
                if (lastLine.EndsWith(">") && lastLine.Length < 150 && !lastLine.Contains("<") &&
                    !lastLine.Contains("=>") && !lastLine.Contains("->"))
                {
                    if (snippet.Contains(":\\") || snippet.Contains("PS ") || snippet.Contains("PS>"))
                        return true;
                }
            }

            // POSIX shells (bash/zsh/wsl). Require a plausible prompt char before the
            // sigil so a lone '$'/'#' in program output is far less likely to match.
            int nl = cleanTail.LastIndexOf('\n');
            string finalLine = (nl >= 0 ? cleanTail.Substring(nl + 1) : cleanTail).TrimEnd();
            if (finalLine.Length > 0)
            {
                char last = finalLine[finalLine.Length - 1];
                if (last == '$' || last == '#' || last == '%')
                {
                    if (finalLine.Length < 2) return false;
                    char prev = finalLine[finalLine.Length - 2];
                    return prev == ' ' || prev == '~' || prev == '/' || prev == ')' ||
                           prev == ']' || char.IsLetterOrDigit(prev);
                }
            }
            return false;
        }

        /// <summary>
        /// Removes ANSI escape sequences and non-printing control characters (keeping
        /// \t, \n and \r) so prompt recognition sees the text a user would see.
        /// </summary>
        public static string StripForPromptScan(string? s)
        {
            if (string.IsNullOrEmpty(s)) return string.Empty;
            s = AnsiStripForScan.Replace(s, string.Empty);
            s = CtrlStripForScan.Replace(s, string.Empty);
            return s;
        }

        /// <summary>
        /// Rewrites cmd.exe arguments so the shell starts in <paramref name="workingDirectory"/>
        /// via an <c>@cd /d "&lt;dir&gt;"</c> prefix on the <c>/K</c> command (case-insensitive match).
        /// </summary>
        public static string GetModifiedArgsForCmd(string? originalArgs, string workingDirectory)
        {
            string cdCommand = $"@cd /d \"{workingDirectory}\"";

            if (string.IsNullOrWhiteSpace(originalArgs))
            {
                return $"/K \"{cdCommand}\"";
            }

            int kIdx = originalArgs.IndexOf("/K", StringComparison.OrdinalIgnoreCase);
            if (kIdx >= 0)
            {
                string afterK = originalArgs.Substring(kIdx + 2).Trim();
                if (string.IsNullOrEmpty(afterK))
                {
                    return originalArgs.Substring(0, kIdx) + $"/K \"{cdCommand}\"";
                }

                if (afterK.StartsWith("\"") && afterK.EndsWith("\"") && afterK.Length >= 2)
                {
                    string innerCommand = afterK.Substring(1, afterK.Length - 2);
                    return originalArgs.Substring(0, kIdx) + $"/K \"{cdCommand} && {innerCommand}\"";
                }
                else
                {
                    return originalArgs.Substring(0, kIdx) + $"/K \"{cdCommand} && {afterK}\"";
                }
            }

            return originalArgs + $" /K \"{cdCommand}\"";
        }
    }
}
