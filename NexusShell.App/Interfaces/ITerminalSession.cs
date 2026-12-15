using System;
namespace NexusShell.App.Interfaces
{
    public interface ITerminalSession : IDisposable
    {
        event Action<string>? OutputReceived;
        event Action<Exception>? UnrecoverableError;
        void Start(string commandLine, string? workingDirectory = null);
        void Resize(int columns, int rows);
        void WriteInput(string input);
        /// <summary>
        /// Sends raw bytes to the child process stdin without appending \\r\\n.
        /// Used for sending arrow-key escape sequences and single keystrokes
        /// to TUI applications.
        /// </summary>
        void WriteRawInput(byte[] data);
        int ProcessId { get; }

        /// <summary>
        /// True when the shell has a child process other than those in <paramref name="ignore"/>.
        /// </summary>
        bool HasChildProcesses(IReadOnlySet<int>? ignore = null);

        /// <summary>
        /// Process ids of the shell's current children. Taken when a command starts, so
        /// processes that were already there (wsl.exe's own session process, a program a
        /// previous command left running) do not keep the new command marked as running.
        /// </summary>
        IReadOnlySet<int> GetChildProcessIds();
        void Refresh();
    }
}
