using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using NexusShell.App.Interfaces;
using NexusShell.Core;

namespace NexusShell.App.Services
{
    /// <summary>
    /// Serves the flow library: the built-in catalog (<see cref="FlowCatalog"/>, rebuilt on every
    /// start so updates always bring current commands) plus the user's own flows, which are the only
    /// ones saved to %AppData%\NexusShell\flows.json. Built-in copies that older versions saved
    /// there are removed the first time this version loads the file.
    /// </summary>
    public sealed class FlowLibrary : IFlowLibrary
    {
        private readonly ILogger<FlowLibrary> _logger;
        private readonly string _path;
        private List<Flow> _flows = new();

        public FlowLibrary(ILogger<FlowLibrary> logger)
        {
            _logger = logger;
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "NexusShell");
            Directory.CreateDirectory(dir);
            _path = Path.Combine(dir, "flows.json");
            Reload();
        }

        public IReadOnlyList<Flow> GetFlows() => _flows;

        public Flow? GetById(string id) =>
            _flows.FirstOrDefault(f => string.Equals(f.Id, id, StringComparison.OrdinalIgnoreCase));

        public void Reload()
        {
            List<Flow?>? stored = null;
            bool readable = true;
            try
            {
                if (File.Exists(_path))
                    stored = JsonSerializer.Deserialize<List<Flow?>>(File.ReadAllText(_path), FlowJson.Options);
            }
            catch (Exception ex)
            {
                // Keep the unreadable file as it is (it may hold the user's flows); use the catalog only.
                readable = false;
                _logger.LogWarning(ex, "flows.json could not be read; showing the built-in flows only.");
            }

            _flows = FlowCatalog.Merge(stored, out int dropped);

            if (readable && dropped > 0)
            {
                _logger.LogInformation("Removed {Count} outdated or duplicate entries from flows.json.", dropped);
                WriteUserFlows();
            }
        }

        public void Save(IEnumerable<Flow> flows)
        {
            var user = flows.Where(f => !f.IsBuiltIn).ToList();
            _flows = FlowCatalog.Merge(user, out _);
            WriteUserFlows();
        }

        private void WriteUserFlows()
        {
            try
            {
                var user = _flows.Where(f => !f.IsBuiltIn).ToList();
                File.WriteAllText(_path, JsonSerializer.Serialize(user, FlowJson.Options));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to save flows.json.");
            }
        }
    }
}
