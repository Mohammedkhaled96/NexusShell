using System;
using Newtonsoft.Json.Linq;

namespace NexusShell.Core
{
    /// <summary>
    /// Reversible protection for a single secret string. The app supplies a Windows
    /// DPAPI implementation; tests supply a fake so the JSON transform can be verified
    /// on any OS.
    /// </summary>
    public interface ISecretCodec
    {
        /// <summary>True when <paramref name="value"/> is already in protected (stored) form.</summary>
        bool IsProtected(string value);

        /// <summary>Returns the protected form of <paramref name="plaintext"/>.</summary>
        string Protect(string plaintext);

        /// <summary>Reverses <see cref="Protect"/>; false when the value cannot be read.</summary>
        bool TryUnprotect(string protectedValue, out string plaintext);
    }

    /// <summary>Outcome of <see cref="SecretJsonProtector.DecryptSecrets"/>.</summary>
    public sealed class SecretDecryptResult
    {
        public SecretDecryptResult(int decrypted, int failed)
        {
            Decrypted = decrypted;
            Failed = failed;
        }

        /// <summary>Protected values that were restored to plaintext.</summary>
        public int Decrypted { get; }

        /// <summary>Protected values that could not be read and were left exactly as stored.</summary>
        public int Failed { get; }
    }

    /// <summary>
    /// Encrypts / decrypts the secret slots of an API Tester JSON document in place.
    /// Only two shapes are touched, anywhere in the tree:
    /// <list type="bullet">
    ///   <item>an object with a <c>Config</c> object → its non-empty string
    ///         <c>token</c>, <c>password</c> and <c>value</c> entries (Bearer token,
    ///         Basic password, API key — including inside history snapshots);</item>
    ///   <item>an object whose <c>IsSecret</c> is <c>true</c> → its non-empty string
    ///         <c>Value</c> (environment variables marked secret).</item>
    /// </list>
    /// Everything else (names, URLs, headers, the Basic username, the API key's name
    /// and location, non-secret variables) is left untouched.
    /// </summary>
    public static class SecretJsonProtector
    {
        private static readonly string[] ConfigSecretKeys = { "token", "password", "value" };

        /// <summary>
        /// Protects every plaintext secret slot. Values the codec already reports as
        /// protected are skipped, so a second call is a no-op.
        /// </summary>
        /// <returns>The number of values encrypted.</returns>
        public static int EncryptSecrets(JToken? root, ISecretCodec codec)
        {
            ArgumentNullException.ThrowIfNull(codec);
            int encrypted = 0;
            VisitSecretSlots(root, slot =>
            {
                string value = (string)slot.Value!;
                if (codec.IsProtected(value)) return;
                slot.Value = codec.Protect(value);
                encrypted++;
            });
            return encrypted;
        }

        /// <summary>
        /// Restores every protected secret slot to plaintext. A value the codec cannot
        /// read is left exactly as stored and counted in <see cref="SecretDecryptResult.Failed"/>.
        /// Plaintext values (legacy files) are left alone and not counted.
        /// </summary>
        public static SecretDecryptResult DecryptSecrets(JToken? root, ISecretCodec codec)
        {
            ArgumentNullException.ThrowIfNull(codec);
            int decrypted = 0;
            int failed = 0;
            VisitSecretSlots(root, slot =>
            {
                string value = (string)slot.Value!;
                if (!codec.IsProtected(value)) return;
                if (codec.TryUnprotect(value, out string plaintext))
                {
                    slot.Value = plaintext;
                    decrypted++;
                }
                else
                {
                    failed++;
                }
            });
            return new SecretDecryptResult(decrypted, failed);
        }

        /// <summary>
        /// Counts secret slots that hold plaintext (non-empty and not protected).
        /// Measured before decryption, a non-zero result identifies a legacy file.
        /// </summary>
        public static int CountPlaintextSecrets(JToken? root, ISecretCodec codec)
        {
            ArgumentNullException.ThrowIfNull(codec);
            int plaintext = 0;
            VisitSecretSlots(root, slot =>
            {
                if (!codec.IsProtected((string)slot.Value!)) plaintext++;
            });
            return plaintext;
        }

        // Calls visit(slot) for every non-empty string value in a secret slot.
        private static void VisitSecretSlots(JToken? token, Action<JValue> visit)
        {
            switch (token)
            {
                case JObject obj:
                    if (GetProperty(obj, "Config") is JObject config)
                    {
                        foreach (string key in ConfigSecretKeys)
                        {
                            if (NonEmptyString(config[key]) is JValue secret)
                                visit(secret);
                        }
                    }

                    if (GetProperty(obj, "IsSecret") is JValue { Type: JTokenType.Boolean } isSecret &&
                        (bool)isSecret &&
                        NonEmptyString(GetProperty(obj, "Value")) is JValue secretValue)
                    {
                        visit(secretValue);
                    }

                    foreach (JProperty property in obj.Properties())
                        VisitSecretSlots(property.Value, visit);
                    break;

                case JArray array:
                    foreach (JToken item in array)
                        VisitSecretSlots(item, visit);
                    break;
            }
        }

        // Model property names are matched case-insensitively (Newtonsoft deserializes
        // them that way, so a hand-edited "isSecret" still drives the model). Config
        // dictionary keys stay case-sensitive, exactly as the app looks them up.
        private static JToken? GetProperty(JObject obj, string name)
            => obj.GetValue(name, StringComparison.OrdinalIgnoreCase);

        private static JValue? NonEmptyString(JToken? token)
            => token is JValue { Type: JTokenType.String } value && !string.IsNullOrEmpty((string?)value)
                ? value
                : null;
    }
}
