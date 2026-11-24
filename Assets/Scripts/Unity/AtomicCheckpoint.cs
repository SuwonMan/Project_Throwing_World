using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace ThrowingWorld.Unity
{
    /// <summary>Verified primary/backup files shared by the map preview and the full run.</summary>
    public sealed class AtomicCheckpoint<T> where T : class
    {
        [Serializable] private sealed class Envelope { public string payload; public string sha256; }

        private readonly string path;
        private readonly Action<T> validate;

        public AtomicCheckpoint(string path, Action<T> validate)
        {
            this.path = path;
            this.validate = validate;
        }

        private T Read(string file)
        {
            var envelope = JsonUtility.FromJson<Envelope>(File.ReadAllText(file, Encoding.UTF8));
            if (envelope == null || string.IsNullOrEmpty(envelope.payload) || envelope.sha256 != Hash(envelope.payload))
                throw new InvalidDataException("Checkpoint checksum mismatch.");
            var data = JsonUtility.FromJson<T>(envelope.payload);
            validate(data);
            return data;
        }

        public T Load(out bool recovered)
        {
            recovered = false;
            Exception primaryError = null;
            if (File.Exists(path))
            {
                try { return Read(path); }
                catch (Exception error) when (IsInvalidOrUnreadable(error)) { primaryError = error; }
            }

            if (File.Exists(path + ".bak"))
            {
                var backup = Read(path + ".bak");
                recovered = true;
                return backup;
            }

            if (primaryError != null) throw primaryError;
            if (File.Exists(path + ".tmp"))
                throw new IOException("No verified checkpoint is available.");
            return null;
        }

        public void Save(T candidate)
        {
            string payload = JsonUtility.ToJson(candidate);
            var envelope = new Envelope { payload = payload, sha256 = Hash(payload) };
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temporary = path + ".tmp";
            byte[] bytes = Encoding.UTF8.GetBytes(JsonUtility.ToJson(envelope));
            using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(true);
            }

            try
            {
                if (File.Exists(path))
                {
                    bool validPrimary = false;
                    try { Read(path); validPrimary = true; }
                    catch (Exception error) when (error is InvalidDataException || error is ArgumentException) { }
                    File.Replace(temporary, path, validPrimary ? path + ".bak" : null);
                }
                else
                {
                    File.Move(temporary, path);
                }
            }
            catch (IOException)
            {
                // Some platforms can report an error after committing the replacement.
                bool committed = false;
                try { committed = JsonUtility.ToJson(Read(path)) == payload; }
                catch (Exception error) when (IsInvalidOrUnreadable(error)) { }
                if (!committed) throw;
            }
        }

        private static bool IsInvalidOrUnreadable(Exception error) =>
            error is IOException || error is InvalidDataException || error is ArgumentException ||
            error is UnauthorizedAccessException;

        private static string Hash(string payload)
        {
            using var hash = SHA256.Create();
            return Convert.ToBase64String(hash.ComputeHash(Encoding.UTF8.GetBytes(payload)));
        }
    }
}
