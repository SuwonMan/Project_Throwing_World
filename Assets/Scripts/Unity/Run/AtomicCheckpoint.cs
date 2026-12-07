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

        internal static string ReadVerifiedPayload(string file)
        {
            var envelope = JsonUtility.FromJson<Envelope>(File.ReadAllText(file, Encoding.UTF8));
            if (envelope == null || string.IsNullOrEmpty(envelope.payload) || envelope.sha256 != Hash(envelope.payload))
                throw new InvalidDataException("Checkpoint checksum mismatch.");
            return envelope.payload;
        }

        private T Read(string file)
        {
            var data = JsonUtility.FromJson<T>(ReadVerifiedPayload(file));
            validate(data);
            return data;
        }

        public T Load(out bool recovered) => Load(out recovered, backupOnlyWhenInvalid: false);

        /// <param name="backupOnlyWhenInvalid">
        /// true면 본 파일이 손상됐을 때만 백업을 씁니다. 본 파일을 IO·권한 문제로 읽지 못하면(잠김 등)
        /// 오래된 백업을 돌려주지 않고 그 예외를 올립니다. 백업 값이 실제보다 낮으면 안 되는 호출(계층 해금 계산)에 씁니다.
        /// </param>
        public T Load(out bool recovered, bool backupOnlyWhenInvalid)
        {
            recovered = false;
            var primary = ReadIfPresent(path, out var primaryError);
            if (primary != null) return primary;
            // Keep an intact checkpoint blocked by its version or current game configuration.
            if (primaryError is NotSupportedException) throw primaryError;
            if (backupOnlyWhenInvalid && primaryError != null && !IsInvalid(primaryError)) throw primaryError;

            var backup = ReadIfPresent(path + ".bak", out var backupError);
            if (backup != null)
            {
                recovered = true;
                return backup;
            }

            // Keep an unreadable copy eligible for retry, even if the other copy is invalid.
            if (primaryError != null && !IsInvalid(primaryError)) throw primaryError;
            if (backupError != null) throw backupError;
            if (primaryError != null) throw primaryError;
            if (File.Exists(path + ".tmp"))
                throw new IOException("No verified checkpoint is available.");
            return null;
        }

        private T ReadIfPresent(string file, out Exception failure)
        {
            failure = null;
            try { return Read(file); }
            catch (FileNotFoundException) { return null; }
            catch (DirectoryNotFoundException) { return null; }
            catch (Exception error) when (IsInvalidOrUnreadable(error) || error is NotSupportedException)
            {
                failure = error;
                return null;
            }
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
                    catch (Exception error) when (IsInvalid(error)) { }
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

        internal static bool IsInvalid(Exception error) => error is InvalidDataException || error is ArgumentException;

        private static bool IsInvalidOrUnreadable(Exception error) =>
            IsInvalid(error) || error is IOException || error is UnauthorizedAccessException;

        private static string Hash(string payload)
        {
            using var hash = SHA256.Create();
            return Convert.ToBase64String(hash.ComputeHash(Encoding.UTF8.GetBytes(payload)));
        }
    }
}
