# API Tester

**Menu:** Managers → API Tester. A Postman-style HTTP client: requests in collections
and folders, environments with `{{variables}}`, auth, history, code snippets, import and
export.

## Files

| File | Role |
|---|---|
| `Models/ApiTesterModels.cs` | `ApiRequest`, `ApiCollection`, `ApiFolder`, `ApiEnvironment`, `ApiVariable`, `ApiHeader`, `ApiParameter`, `ApiAuth`, `ApiResponse`, `ApiHistoryEntry`, enums |
| `Services/ApiTesterService.cs` (`IApiTesterService`) | Sends requests (own `HttpClient`, 60 s timeout), variable substitution, code snippets, storage |
| `NexusShell.Core/SecretJsonProtector.cs` | Encrypts/decrypts secret fields in the saved JSON (tested with a stand-in codec in `SecretJsonProtectorTests`) |
| `ViewModels/ApiTesterViewModel.cs`, `Views/ApiTesterWindow.xaml(.cs)`, `Views/ApiResponseWindow.xaml(.cs)` | UI |

## Storage

`%AppData%\NexusShell\ApiTester\collections.json`, `environments.json`, `history.json`
(last 100 entries). Bearer tokens, basic-auth passwords, API-key values and variables
marked secret are DPAPI-encrypted on save and decrypted on load; plain files written by
older versions are re-saved encrypted the first time they are read. Before a request
goes into history, its auth values and sensitive headers (`Authorization`, `X-API-Key`,
`Cookie`…) are stripped. **Export** writes plain JSON where the user chooses; the README
tells users to treat an export with credentials as a secret.

## Rules

- **TLS is always validated.** Never add `ServerCertificateCustomValidationCallback` or
  an "ignore certificate errors" option (Sonar S4830).
- Never log request or response bodies, headers or auth values.
- A new secret field must be added to `SecretJsonProtector`'s rules with a test, so it
  is encrypted at rest.
- Keyboard: `Ctrl+Enter` send, `Esc` cancel, `Ctrl+S` save, `Apps`/`Shift+F10` row menu.
  Keep these working and listed in Help section 4.

## Verify

`SecretJsonProtectorTests` for the transform. By hand: send GET/POST to a public echo
API, use an environment variable, save to a collection, restart and reopen (secrets
still work, files on disk show ciphertext), cancel a slow request.
