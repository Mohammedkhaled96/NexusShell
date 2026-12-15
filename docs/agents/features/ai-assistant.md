# AI assistant (NexusAI)

**Menu:** AI. Generates shell commands from plain language, explains, summarizes and
cleans terminal output, and chats about it. Uses Groq's OpenAI-compatible API with the
user's own API key.

## Files

| File | Role |
|---|---|
| `Services/AIService.cs` (`IAIService`) | All calls to Groq: command generation, explain, summarize, clean, chat; "auto" model resolution; error mapping |
| `Services/AIServiceException.cs` | User-facing failure with a readable message |
| `NexusShell.Core/GroqModels.cs` | Model lists (`SelectableModels`, `AutoPreference`), reasoning/non-chat model rules, choosing the "auto" model from `/models` — tested in `GroqModelsTests` |
| `ViewModels/AIChatViewModel.cs`, `Views/AIChatWindow.xaml(.cs)` | Chat window (`AIService` prunes the history it sends to the system message plus the last 10 exchanges, `KeepRecentPairs`) |
| `ViewModels/AIResponseViewModel.cs`, `Views/AIResponseWindow.xaml(.cs)` | Read-only result window with "Chat about this" |
| `Views/AICommandPromptWindow.xaml(.cs)` | "Ask AI for a command" input |
| `ViewModels/MainViewModel.cs` | `AskAICommand`, `Explain*/Summarize*/Clean*/ChatAbout*` commands (all output or latest output) |
| `Models/AppSettings.cs` → `AIConfig` | `ApiKey` (DPAPI-encrypted on disk), `Model` (`"auto"` by default), `Language` |

## How it works

- `AIService` uses the named `HttpClient` `"groq"` (60 s timeout, standard resilience
  handler: retries, circuit breaker). Endpoints: `https://api.groq.com/openai/v1/chat/completions`
  and `/models`.
- Every system prompt adds the user's response language from settings.
- Output sent to the model is truncated (12,000 characters) with a visible marker.
- `"auto"` tries the default model, and when the key can't use it, picks the first
  available model from `GroqModels.AutoPreference` using the live `/models` list.
- Failures become `AIServiceException` with a message the user can act on (for example
  "AI Service is not configured. Please add your Groq API key in Settings."). Windows
  show the message; they don't crash.

## How to: common changes

- **Add or retire a model:** edit `GroqModels` lists and update `GroqModelsTests`.
  Never make a hard-coded model the only path for "auto".
- **Add an AI action** (e.g. "Translate output"): add a method to `IAIService` and
  `AIService` (system prompt + language instruction + truncation + cancellation), a
  command on `MainViewModel` (add it to `GetAvailableCommands` so it can get a
  shortcut), a menu item with an `AutomationProperties.Name` in `MainWindow.xaml`, and
  a line in the Help text.

## Rules

- The API key is only ever sent to Groq, in the `Authorization` header. Never log it,
  never put it in a URL, never write it in plain text (`ConfigManager` encrypts it).
- Never log prompts or terminal output sent to the model.
- Pass a `CancellationToken` through every call; the UI must stay responsive.
- Responses are read by screen readers: ask the model for plain text/Markdown without
  decorative symbols, and show results in a focusable, read-only text control.

## Verify

`GroqModelsTests` for model logic. By hand: with no key → a clear "add your key" message;
with a key → each AI menu item returns a result; cancel works; errors don't crash.
