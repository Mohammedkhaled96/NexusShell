using System.Text.Json;

namespace NexusShell.Core
{
    /// <summary>
    /// Model selection and response parsing for the Groq chat API, kept free of HTTP
    /// and UI so it can be unit-tested. Groq retires models on a schedule (see
    /// https://console.groq.com/docs/deprecations): llama-3.3-70b-versatile and
    /// llama-3.1-8b-instant were shut down on 2026-08-16 for non-enterprise keys, which
    /// is why a hard-coded default must never be the only way "auto" can find a model.
    /// </summary>
    public static class GroqModels
    {
        /// <summary>
        /// What "auto" tries first: Groq's recommended replacement for
        /// llama-3.3-70b-versatile, listed as a production model.
        /// </summary>
        public const string DefaultModel = "openai/gpt-oss-120b";

        /// <summary>Models offered in Settings besides "auto" (Groq production chat models).</summary>
        public static readonly IReadOnlyList<string> SelectableModels = new[]
        {
            "openai/gpt-oss-120b",
            "openai/gpt-oss-20b",
        };

        /// <summary>
        /// When the default is unavailable to a key, "auto" picks the first of these the
        /// key can use, then any other chat model.
        /// </summary>
        public static readonly IReadOnlyList<string> AutoPreference = new[]
        {
            "openai/gpt-oss-120b",
            "openai/gpt-oss-20b",
            "llama-3.3-70b-versatile",   // still served to enterprise keys
            "llama-3.1-8b-instant",
        };

        /// <summary>
        /// Groq lists speech, text-to-speech and safety-classifier models in the same
        /// /models endpoint; none of them can answer a chat request.
        /// </summary>
        private static readonly string[] NonChatMarkers =
        {
            "whisper", "orpheus", "tts", "prompt-guard", "llama-guard", "safeguard",
        };

        /// <summary>
        /// gpt-oss models reason before answering. Their reasoning shares the completion
        /// token budget, so callers give them extra room and ask for low effort.
        /// </summary>
        public static bool IsReasoningModel(string? model) =>
            model != null && model.StartsWith("openai/gpt-oss", StringComparison.OrdinalIgnoreCase);

        /// <summary>True for model ids that cannot serve a chat completion.</summary>
        public static bool IsNonChatModel(string id)
        {
            foreach (var marker in NonChatMarkers)
                if (id.Contains(marker, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        /// <summary>
        /// Chooses the model "auto" should use from the body of
        /// GET https://api.groq.com/openai/v1/models (<c>{"data":[{"id":...,"active":...}]}</c>).
        /// Entries marked <c>"active": false</c> and non-chat models are skipped. Returns the
        /// first <see cref="AutoPreference"/> entry present, otherwise the first remaining chat
        /// model in id order, otherwise null (also for an unreadable body).
        /// </summary>
        public static string? PickAutoModel(string? modelsJson, string? exclude = null)
        {
            if (string.IsNullOrWhiteSpace(modelsJson)) return null;

            var available = new List<string>();
            try
            {
                using var doc = JsonDocument.Parse(modelsJson);
                if (!doc.RootElement.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array)
                    return null;

                foreach (var entry in data.EnumerateArray())
                {
                    if (entry.ValueKind != JsonValueKind.Object) continue;
                    if (!entry.TryGetProperty("id", out var idEl) || idEl.ValueKind != JsonValueKind.String) continue;
                    if (entry.TryGetProperty("active", out var activeEl) && activeEl.ValueKind == JsonValueKind.False) continue;

                    var id = idEl.GetString();
                    if (string.IsNullOrWhiteSpace(id) || IsNonChatModel(id)) continue;
                    if (exclude != null && string.Equals(id, exclude, StringComparison.OrdinalIgnoreCase)) continue;
                    available.Add(id);
                }
            }
            catch (JsonException)
            {
                return null;
            }

            foreach (var preferred in AutoPreference)
                foreach (var id in available)
                    if (string.Equals(id, preferred, StringComparison.OrdinalIgnoreCase)) return id;

            available.Sort(StringComparer.Ordinal);
            return available.Count > 0 ? available[0] : null;
        }

        /// <summary>
        /// The human-readable message in a Groq/OpenAI-style error body
        /// (<c>{"error":{"message":...}}</c>), or null when the body has none.
        /// </summary>
        public static string? ExtractErrorMessage(string? errorBody)
        {
            var error = ReadError(errorBody);
            return error?.Message;
        }

        /// <summary>
        /// True when Groq rejected the request because the model does not exist or the
        /// key has no access to it (HTTP 404 with error code <c>model_not_found</c>).
        /// </summary>
        public static bool IsModelNotFound(int statusCode, string? errorBody)
        {
            if (statusCode != 404) return false;
            var error = ReadError(errorBody);
            return error != null && string.Equals(error.Code, "model_not_found", StringComparison.OrdinalIgnoreCase);
        }

        private sealed record ErrorInfo(string? Message, string? Code);

        private static ErrorInfo? ReadError(string? body)
        {
            if (string.IsNullOrWhiteSpace(body)) return null;
            try
            {
                using var doc = JsonDocument.Parse(body);
                if (doc.RootElement.ValueKind != JsonValueKind.Object ||
                    !doc.RootElement.TryGetProperty("error", out var error) ||
                    error.ValueKind != JsonValueKind.Object)
                    return null;

                string? message = error.TryGetProperty("message", out var m) && m.ValueKind == JsonValueKind.String
                    ? m.GetString() : null;
                string? code = error.TryGetProperty("code", out var c) && c.ValueKind == JsonValueKind.String
                    ? c.GetString() : null;
                return new ErrorInfo(message, code);
            }
            catch (JsonException)
            {
                return null;
            }
        }
    }
}
