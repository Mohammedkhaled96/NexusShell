using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NexusShell.Core;

namespace NexusShell.Tests
{
    /// <summary>
    /// Verifies the JSON transform that encrypts the API Tester's secrets at rest.
    /// A fake reversible codec stands in for DPAPI, so the walk itself is tested on
    /// any OS; the DPAPI round trip is a manual check on Windows.
    /// </summary>
    public class SecretJsonProtectorTests
    {
        private const string FakePrefix = "enc:fake:";

        /// <summary>Reversible stand-in for DPAPI: "enc:fake:" + Base64(UTF-8).</summary>
        private sealed class FakeCodec : ISecretCodec
        {
            public bool IsProtected(string value) => value.StartsWith(FakePrefix, StringComparison.Ordinal);

            public string Protect(string plaintext)
                => FakePrefix + Convert.ToBase64String(Encoding.UTF8.GetBytes(plaintext));

            public bool TryUnprotect(string protectedValue, out string plaintext)
            {
                plaintext = string.Empty;
                if (!IsProtected(protectedValue)) return false;
                plaintext = Encoding.UTF8.GetString(Convert.FromBase64String(protectedValue.Substring(FakePrefix.Length)));
                return true;
            }
        }

        /// <summary>Recognises protected values but can never read them (wrong user / machine).</summary>
        private sealed class UnreadableCodec : ISecretCodec
        {
            public bool IsProtected(string value) => value.StartsWith(FakePrefix, StringComparison.Ordinal);
            public string Protect(string plaintext) => throw new InvalidOperationException("not used");
            public bool TryUnprotect(string protectedValue, out string plaintext)
            {
                plaintext = string.Empty;
                return false;
            }
        }

        private static readonly FakeCodec Codec = new();

        // Shape written by ApiTesterService for collections.json (Newtonsoft defaults).
        private const string CollectionsJson = """
        [
          {
            "Id": "6f1c5f2e-0000-4000-8000-000000000001",
            "Name": "Payments",
            "IsExpanded": true,
            "Auth": { "Type": "Bearer", "Config": { "token": "collection-token" } },
            "Folders": [
              {
                "Id": "6f1c5f2e-0000-4000-8000-000000000002",
                "Name": "Admin",
                "IsExpanded": true,
                "Folders": [],
                "Requests": [
                  {
                    "Id": "6f1c5f2e-0000-4000-8000-000000000003",
                    "Name": "Nested basic",
                    "Method": 0,
                    "Url": "https://api.example.com/admin",
                    "Parameters": [],
                    "Headers": [],
                    "Auth": { "Type": "Basic", "Config": { "username": "root", "password": "nested-pass" } },
                    "BodyType": 0, "RawType": 0, "BodyContent": "", "PreRequestScript": "", "TestScript": ""
                  }
                ]
              }
            ],
            "Requests": [
              {
                "Id": "6f1c5f2e-0000-4000-8000-000000000004",
                "Name": "Get invoices",
                "Method": 0,
                "Url": "https://api.example.com/invoices?status=open",
                "Parameters": [ { "Key": "page", "Value": "1", "IsEnabled": true } ],
                "Headers": [ { "Key": "Accept", "Value": "application/json", "IsEnabled": true } ],
                "Auth": { "Type": "Bearer", "Config": { "token": "tok-123" } },
                "BodyType": 0, "RawType": 0, "BodyContent": "", "PreRequestScript": "", "TestScript": ""
              },
              {
                "Id": "6f1c5f2e-0000-4000-8000-000000000005",
                "Name": "Login",
                "Method": 1,
                "Url": "https://api.example.com/login",
                "Parameters": [],
                "Headers": [ { "Key": "X-Trace", "Value": "trace-value", "IsEnabled": true } ],
                "Auth": { "Type": "Basic", "Config": { "username": "alice", "password": "p@ss-word" } },
                "BodyType": 1, "RawType": 0, "BodyContent": "{\"remember\":true}", "PreRequestScript": "", "TestScript": ""
              },
              {
                "Id": "6f1c5f2e-0000-4000-8000-000000000006",
                "Name": "Search",
                "Method": 0,
                "Url": "https://api.example.com/search",
                "Parameters": [],
                "Headers": [],
                "Auth": { "Type": "ApiKey", "Config": { "key": "X-API-Key", "value": "key-456", "location": "Header" } },
                "BodyType": 0, "RawType": 0, "BodyContent": "", "PreRequestScript": "", "TestScript": ""
              }
            ]
          }
        ]
        """;

        private const string EnvironmentsJson = """
        [
          {
            "Id": "0a0a0a0a-0000-4000-8000-000000000001",
            "Name": "Staging",
            "Variables": [
              { "Name": "baseUrl", "Value": "https://staging.example.com", "IsSecret": false, "IsEnabled": true },
              { "Name": "apiToken", "Value": "env-secret-token", "IsSecret": true, "IsEnabled": true },
              { "Name": "region", "Value": "eu-west-1", "IsSecret": false, "IsEnabled": true },
              { "Name": "dbPassword", "Value": "env-db-pass", "IsSecret": true, "IsEnabled": false }
            ]
          }
        ]
        """;

        private const string HistoryJson = """
        [
          {
            "Id": "0b0b0b0b-0000-4000-8000-000000000001",
            "Timestamp": "2026-12-01T10:15:00",
            "Method": 0,
            "Url": "https://api.example.com/invoices",
            "StatusCode": 200,
            "ResponseTimeMs": 42,
            "RequestSnapshot": {
              "Id": "0b0b0b0b-0000-4000-8000-000000000002",
              "Name": "Get invoices",
              "Method": 0,
              "Url": "https://api.example.com/invoices",
              "Parameters": [],
              "Headers": [ { "Key": "Accept", "Value": "application/json", "IsEnabled": true } ],
              "Auth": { "Type": "Bearer", "Config": { "token": "history-token" } },
              "BodyType": 0, "RawType": 0, "BodyContent": "", "PreRequestScript": "", "TestScript": ""
            }
          }
        ]
        """;

        private static JToken Parse(string json) => JToken.Parse(json);

        private static string Text(JToken token) => token.ToString(Formatting.None);

        // ── Encryption: what must be encrypted ──────────────────────────────

        [Fact]
        public void Encrypt_Collections_RemovesBearerBasicAndApiKeySecrets()
        {
            var doc = Parse(CollectionsJson);

            int encrypted = SecretJsonProtector.EncryptSecrets(doc, Codec);

            // collection token + nested password + request token + password + api key
            Assert.Equal(5, encrypted);
            string json = Text(doc);
            Assert.DoesNotContain("tok-123", json);
            Assert.DoesNotContain("p@ss-word", json);
            Assert.DoesNotContain("key-456", json);
            Assert.DoesNotContain("nested-pass", json);
            Assert.DoesNotContain("collection-token", json);
            Assert.Equal(0, SecretJsonProtector.CountPlaintextSecrets(doc, Codec));
        }

        [Fact]
        public void Encrypt_Collections_StoresProtectedForm()
        {
            var doc = Parse(CollectionsJson);
            SecretJsonProtector.EncryptSecrets(doc, Codec);

            var token = (string)doc[0]!["Requests"]![0]!["Auth"]!["Config"]!["token"]!;
            Assert.StartsWith(FakePrefix, token);
            Assert.True(Codec.TryUnprotect(token, out var plain));
            Assert.Equal("tok-123", plain);
        }

        [Fact]
        public void Encrypt_Collections_LeavesNonSecretValuesUntouched()
        {
            var doc = Parse(CollectionsJson);
            SecretJsonProtector.EncryptSecrets(doc, Codec);

            var collection = doc[0]!;
            var get = collection["Requests"]![0]!;
            var login = collection["Requests"]![1]!;
            var search = collection["Requests"]![2]!;

            Assert.Equal("Payments", (string)collection["Name"]!);
            Assert.Equal("https://api.example.com/invoices?status=open", (string)get["Url"]!);
            Assert.Equal("application/json", (string)get["Headers"]![0]!["Value"]!);
            Assert.Equal("1", (string)get["Parameters"]![0]!["Value"]!);
            Assert.Equal("trace-value", (string)login["Headers"]![0]!["Value"]!);
            Assert.Equal("alice", (string)login["Auth"]!["Config"]!["username"]!);
            Assert.Equal("{\"remember\":true}", (string)login["BodyContent"]!);
            Assert.Equal("X-API-Key", (string)search["Auth"]!["Config"]!["key"]!);
            Assert.Equal("Header", (string)search["Auth"]!["Config"]!["location"]!);
            Assert.Equal("root", (string)collection["Folders"]![0]!["Requests"]![0]!["Auth"]!["Config"]!["username"]!);
        }

        [Fact]
        public void Encrypt_History_EncryptsRequestSnapshotToken()
        {
            var doc = Parse(HistoryJson);

            Assert.Equal(1, SecretJsonProtector.EncryptSecrets(doc, Codec));

            var token = (string)doc[0]!["RequestSnapshot"]!["Auth"]!["Config"]!["token"]!;
            Assert.StartsWith(FakePrefix, token);
            Assert.DoesNotContain("history-token", Text(doc));
            Assert.Equal("https://api.example.com/invoices", (string)doc[0]!["Url"]!);
            Assert.Equal("application/json", (string)doc[0]!["RequestSnapshot"]!["Headers"]![0]!["Value"]!);
        }

        [Fact]
        public void Encrypt_Environments_EncryptsOnlyVariablesMarkedSecret()
        {
            var doc = Parse(EnvironmentsJson);

            Assert.Equal(2, SecretJsonProtector.EncryptSecrets(doc, Codec));

            var vars = doc[0]!["Variables"]!;
            Assert.Equal("https://staging.example.com", (string)vars[0]!["Value"]!);
            Assert.StartsWith(FakePrefix, (string)vars[1]!["Value"]!);
            Assert.Equal("eu-west-1", (string)vars[2]!["Value"]!);
            Assert.StartsWith(FakePrefix, (string)vars[3]!["Value"]!);   // secret even when disabled
            Assert.Equal("apiToken", (string)vars[1]!["Name"]!);
            Assert.DoesNotContain("env-secret-token", Text(doc));
            Assert.DoesNotContain("env-db-pass", Text(doc));
        }

        // ── Idempotence and round trip ──────────────────────────────────────

        [Fact]
        public void Encrypt_Twice_SecondCallChangesNothing()
        {
            var doc = Parse(CollectionsJson);
            SecretJsonProtector.EncryptSecrets(doc, Codec);
            string once = Text(doc);

            int second = SecretJsonProtector.EncryptSecrets(doc, Codec);

            Assert.Equal(0, second);
            Assert.Equal(once, Text(doc));
        }

        [Theory]
        [InlineData(CollectionsJson)]
        [InlineData(EnvironmentsJson)]
        [InlineData(HistoryJson)]
        public void Decrypt_RestoresEveryValueExactly(string json)
        {
            var original = Parse(json);
            var doc = original.DeepClone();
            int encrypted = SecretJsonProtector.EncryptSecrets(doc, Codec);

            var result = SecretJsonProtector.DecryptSecrets(doc, Codec);

            Assert.Equal(encrypted, result.Decrypted);
            Assert.Equal(0, result.Failed);
            Assert.True(JToken.DeepEquals(original, doc), "decrypted document differs from the original");
        }

        [Fact]
        public void RoundTrip_PreservesNonAsciiSecrets()
        {
            var doc = Parse("""{ "Auth": { "Config": { "password": "كلمة-سر-🔐" } } }""");
            SecretJsonProtector.EncryptSecrets(doc, Codec);
            SecretJsonProtector.DecryptSecrets(doc, Codec);
            Assert.Equal("كلمة-سر-🔐", (string)doc["Auth"]!["Config"]!["password"]!);
        }

        // ── Legacy (pre-upgrade) plaintext files ─────────────────────────────

        [Fact]
        public void LegacyPlaintext_IsDetected_DecryptLeavesIt_EncryptMigratesIt()
        {
            var doc = Parse(EnvironmentsJson);
            string before = Text(doc);

            Assert.Equal(2, SecretJsonProtector.CountPlaintextSecrets(doc, Codec));

            var result = SecretJsonProtector.DecryptSecrets(doc, Codec);
            Assert.Equal(0, result.Decrypted);
            Assert.Equal(0, result.Failed);
            Assert.Equal(before, Text(doc));

            Assert.Equal(2, SecretJsonProtector.EncryptSecrets(doc, Codec));
            Assert.Equal(0, SecretJsonProtector.CountPlaintextSecrets(doc, Codec));
            Assert.DoesNotContain("env-secret-token", Text(doc));
        }

        [Fact]
        public void PartiallyMigratedDocument_CountsOnlyPlaintextSlots()
        {
            var doc = Parse(CollectionsJson);
            SecretJsonProtector.EncryptSecrets(doc, Codec);
            doc[0]!["Requests"]![0]!["Auth"]!["Config"]!["token"] = "re-entered-in-plaintext";

            Assert.Equal(1, SecretJsonProtector.CountPlaintextSecrets(doc, Codec));
        }

        // ── Values that cannot be decrypted ─────────────────────────────────

        [Fact]
        public void Decrypt_WithUnreadableCodec_LeavesStoredTextByteIdentical_AndReportsFailures()
        {
            var doc = Parse(CollectionsJson);
            SecretJsonProtector.EncryptSecrets(doc, Codec);
            string stored = doc.ToString(Formatting.Indented);

            var result = SecretJsonProtector.DecryptSecrets(doc, new UnreadableCodec());

            Assert.Equal(0, result.Decrypted);
            Assert.Equal(5, result.Failed);
            Assert.Equal(stored, doc.ToString(Formatting.Indented));
        }

        // ── No-ops ───────────────────────────────────────────────────────────

        [Fact]
        public void EmptySecretSlots_AreNoOps()
        {
            var doc = Parse("""
            [
              { "Auth": { "Type": "Bearer", "Config": { "token": "" } } },
              { "Auth": { "Type": "Basic",  "Config": { "username": "bob", "password": "" } } },
              { "Name": "empty", "Value": "", "IsSecret": true },
              { "Name": "null",  "Value": null, "IsSecret": true }
            ]
            """);
            string before = Text(doc);

            Assert.Equal(0, SecretJsonProtector.CountPlaintextSecrets(doc, Codec));
            Assert.Equal(0, SecretJsonProtector.EncryptSecrets(doc, Codec));
            Assert.Equal(before, Text(doc));
        }

        [Fact]
        public void NullDocument_IsANoOp()
        {
            Assert.Equal(0, SecretJsonProtector.EncryptSecrets(null, Codec));
            Assert.Equal(0, SecretJsonProtector.CountPlaintextSecrets(null, Codec));
            var result = SecretJsonProtector.DecryptSecrets(null, Codec);
            Assert.Equal(0, result.Decrypted);
            Assert.Equal(0, result.Failed);
        }

        [Fact]
        public void OnlyTheTwoSecretShapesAreTouched()
        {
            // "token"/"password"/"value" outside a Config object, and "Value" on an object
            // whose IsSecret is false or not a boolean, are not secrets.
            var doc = Parse("""
            {
              "token": "top-level-token",
              "Headers": [ { "Key": "password", "Value": "header-value" } ],
              "Variables": [
                { "Name": "a", "Value": "not-secret", "IsSecret": false },
                { "Name": "b", "Value": "string-flag", "IsSecret": "true" }
              ],
              "Config": { "username": "u", "location": "Query" }
            }
            """);
            string before = Text(doc);

            Assert.Equal(0, SecretJsonProtector.EncryptSecrets(doc, Codec));
            Assert.Equal(before, Text(doc));
        }
    }
}
