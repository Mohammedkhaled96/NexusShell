namespace NexusShell.App.Models
{
    /// <summary>
    /// Requests a terminal tab passes to the view that renders its output
    /// (<see cref="Views.TerminalView"/>), for things only the renderer can do.
    /// </summary>
    public enum RendererAction
    {
        /// <summary>Open the Find bar over the output (View &gt; Find, Ctrl+F).</summary>
        Find,

        /// <summary>Close the Find bar (Escape).</summary>
        CloseFind,

        /// <summary>Copy the most recent command block's output to the clipboard.</summary>
        CopyLatestOutput,

        /// <summary>Move focus to the previous command block.</summary>
        PreviousBlock,

        /// <summary>Move focus to the next command block.</summary>
        NextBlock
    }
}
