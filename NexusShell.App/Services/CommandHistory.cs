using NexusShell.App.Interfaces;
using NexusShell.Core;
using System.Collections.Generic;
namespace NexusShell.App.Services
{
    /// <summary>
    /// The app's command history, shared by every tab. Each tab browses it with its own
    /// <see cref="CommandHistoryBrowser"/>; both classes are unit-tested in NexusShell.Tests.
    /// </summary>
    public class CommandHistory : ICommandHistory
    {
        private readonly CommandHistoryBuffer _buffer = new CommandHistoryBuffer();

        public void Add(string command) => _buffer.Add(command);

        public IReadOnlyList<string> GetAll() => _buffer.Entries;
    }
}
