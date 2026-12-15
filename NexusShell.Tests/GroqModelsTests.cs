using NexusShell.Core;

namespace NexusShell.Tests
{
    public class GroqModelsTests
    {
        // The error Groq returned for a retired model, as logged by the app on 2026-12-14.
        private const string ModelNotFoundBody =
            """{"error":{"message":"The model `llama-3.3-70b-versatile` does not exist or you do not have access to it.","type":"invalid_request_error","code":"model_not_found"}}""";

        private static string Models(params (string id, bool? active)[] entries)
        {
            var items = entries.Select(e => e.active is null
                ? $$"""{"id":"{{e.id}}","object":"model"}"""
                : $$"""{"id":"{{e.id}}","object":"model","active":{{(e.active.Value ? "true" : "false")}}}""");
            return $$"""{"object":"list","data":[{{string.Join(",", items)}}]}""";
        }

        [Fact]
        public void Default_is_not_a_retired_model()
        {
            Assert.Equal("openai/gpt-oss-120b", GroqModels.DefaultModel);
            Assert.DoesNotContain("llama-3.3-70b-versatile", GroqModels.SelectableModels);
            Assert.DoesNotContain("mixtral-8x7b-32768", GroqModels.SelectableModels);
            Assert.DoesNotContain("gemma2-9b-it", GroqModels.SelectableModels);
        }

        [Fact]
        public void Model_not_found_is_recognised()
        {
            Assert.True(GroqModels.IsModelNotFound(404, ModelNotFoundBody));
        }

        [Theory]
        [InlineData(401)]
        [InlineData(400)]
        [InlineData(500)]
        public void Model_not_found_needs_status_404(int status)
        {
            Assert.False(GroqModels.IsModelNotFound(status, ModelNotFoundBody));
        }

        [Theory]
        [InlineData("""{"error":{"message":"Not found","code":"not_found"}}""")]
        [InlineData("""{"error":"plain string"}""")]
        [InlineData("not json")]
        [InlineData("")]
        [InlineData(null)]
        public void Other_404_bodies_are_not_model_not_found(string? body)
        {
            Assert.False(GroqModels.IsModelNotFound(404, body));
        }

        [Fact]
        public void Error_message_is_extracted()
        {
            Assert.Equal(
                "The model `llama-3.3-70b-versatile` does not exist or you do not have access to it.",
                GroqModels.ExtractErrorMessage(ModelNotFoundBody));
        }

        [Theory]
        [InlineData("<html>Bad gateway</html>")]
        [InlineData("""{"detail":"x"}""")]
        [InlineData("[]")]
        [InlineData("")]
        [InlineData(null)]
        public void Error_message_is_null_when_absent(string? body)
        {
            Assert.Null(GroqModels.ExtractErrorMessage(body));
        }

        [Fact]
        public void Auto_prefers_the_default_when_available()
        {
            var json = Models(("llama-3.1-8b-instant", true), ("openai/gpt-oss-20b", true), ("openai/gpt-oss-120b", true));
            Assert.Equal("openai/gpt-oss-120b", GroqModels.PickAutoModel(json));
        }

        [Fact]
        public void Auto_follows_the_preference_order()
        {
            var json = Models(("llama-3.3-70b-versatile", true), ("openai/gpt-oss-20b", true));
            Assert.Equal("openai/gpt-oss-20b", GroqModels.PickAutoModel(json));
        }

        [Fact]
        public void Auto_skips_inactive_models()
        {
            var json = Models(("openai/gpt-oss-120b", false), ("openai/gpt-oss-20b", true));
            Assert.Equal("openai/gpt-oss-20b", GroqModels.PickAutoModel(json));
        }

        [Fact]
        public void Missing_active_flag_counts_as_active()
        {
            var json = Models(("openai/gpt-oss-120b", null));
            Assert.Equal("openai/gpt-oss-120b", GroqModels.PickAutoModel(json));
        }

        [Fact]
        public void Auto_never_picks_speech_tts_or_guard_models()
        {
            var json = Models(
                ("whisper-large-v3", true),
                ("canopylabs/orpheus-v1-english", true),
                ("meta-llama/llama-prompt-guard-2-86m", true),
                ("openai/gpt-oss-safeguard-20b", true));
            Assert.Null(GroqModels.PickAutoModel(json));
        }

        [Fact]
        public void Auto_falls_back_to_any_chat_model_in_id_order()
        {
            var json = Models(("whisper-large-v3", true), ("zeta/chat-x", true), ("qwen/qwen3.8-27b", true));
            Assert.Equal("qwen/qwen3.8-27b", GroqModels.PickAutoModel(json));
        }

        [Fact]
        public void Auto_can_exclude_the_model_that_just_failed()
        {
            var json = Models(("openai/gpt-oss-120b", true), ("openai/gpt-oss-20b", true));
            Assert.Equal("openai/gpt-oss-20b", GroqModels.PickAutoModel(json, exclude: "openai/gpt-oss-120b"));
        }

        [Theory]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData(null)]
        [InlineData("not json")]
        [InlineData("""{"object":"list"}""")]
        [InlineData("""{"data":{}}""")]
        [InlineData("""{"data":[1,"x",{"active":true},{"id":5}]}""")]
        public void Auto_returns_null_for_unusable_bodies(string? body)
        {
            Assert.Null(GroqModels.PickAutoModel(body));
        }

        [Theory]
        [InlineData("openai/gpt-oss-120b", true)]
        [InlineData("OpenAI/GPT-OSS-20B", true)]
        [InlineData("llama-3.3-70b-versatile", false)]
        [InlineData("qwen/qwen3.8-27b", false)]
        [InlineData(null, false)]
        public void Reasoning_models_are_the_gpt_oss_family(string? model, bool expected)
        {
            Assert.Equal(expected, GroqModels.IsReasoningModel(model));
        }
    }
}
