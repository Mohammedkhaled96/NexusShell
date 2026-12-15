using System;

namespace NexusShell.App.Services
{
    /// <summary>
    /// An AI request that produced no usable answer. <see cref="Exception.Message"/> is
    /// written for the user (missing key, model not available, timeout, ...) and can be
    /// shown as-is.
    /// </summary>
    public sealed class AIServiceException : Exception
    {
        public AIServiceException(string message) : base(message) { }
    }
}
