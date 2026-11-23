using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

using SHUU.Utils.Data;

namespace SHUU.UserSide.Addons.PlayerPrefsSync
{
    using PlayerPrefsFileEncryption = SHUUPreferences_PlayerPrefsSync.Encryption;



    public static class SHUU_PlayerPrefsSync
    {
        #region Variables
        private const string LogPrefix = "[SHUU PlayerPrefsSync]";

        private const string InternalKeyPrefix = "SHUU.PlayerPrefsSync.";
        private const string FileHashKey = InternalKeyPrefix + "FileHash";

        private const string BackupExtension = ".bak";
        private const string CorruptExtension = ".corrupt";
        private const string TempExtension = ".tmp";



        #region Callbacks
        #region XML doc
        /// <summary>
        /// The file was loaded into the PlayerPrefs. The first load happens before any scene loads (so before your scripts can subscribe), later ones come from Reload.
        /// </summary>
        #endregion
        public static event Action OnFileApplied;

        #region XML doc
        /// <summary>
        /// The PlayerPrefs were written into the file (gives the file path).
        /// </summary>
        #endregion
        public static event Action<string> OnFileWritten;
        #endregion



        #region XML doc
        /// <summary>
        /// Whether the sync is running (it's set up, turned on, and its settings are valid).
        /// </summary>
        #endregion
        public static bool IsActive { get; private set; }

        #region XML doc
        /// <summary>
        /// Whether a file was loaded into the PlayerPrefs this session (false on a first launch, or if the file was skipped because it hadn't changed).
        /// </summary>
        #endregion
        public static bool LoadedFromFile { get; private set; }

        #region XML doc
        /// <summary>
        /// Full path of the PlayerPrefs file. Null while the sync isn't active.
        /// </summary>
        #endregion
        public static string FilePath { get; private set; }

        #region XML doc
        /// <summary>
        /// Keys the sync knows about without the native scan (keys from the file, Known Keys, Track). Only matters on platforms the scan doesn't cover.
        /// </summary>
        #endregion
        public static IReadOnlyCollection<string> TrackedKeys => trackedKeys;


        internal static SHUUPreferences_PlayerPrefsSync Prefs { get; private set; }


        private static readonly HashSet<string> trackedKeys = new HashSet<string>(StringComparer.Ordinal);

        private static string lastWrittenJson;

        #if UNITY_EDITOR || UNITY_STANDALONE
        private static readonly bool PlatformSupported = true;
        #else
        private static readonly bool PlatformSupported = false;
        #endif

        private static bool started;
        private static bool quitting;
        private static bool scanErrorLogged;
        private static bool lastReadWasPlainFallback;
        #endregion




        #region Main
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Initialize()
        {
            ResetState();

            TryStart();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void BeforeSceneLoad()
        {
            if (!started) TryStart();

            if (IsActive) PlayerPrefsSyncRunner.Create();
        }


        private static void TryStart()
        {
            Prefs = SHUUPreferences_PlayerPrefsSync.Instance;

            if (Prefs == null) return;

            started = true;


            if (!Prefs.syncEnabled) return;

            if (!PlatformSupported)
            {
                Debug.Log($"{LogPrefix} Off on this platform: the sync only runs on Windows, macOS and Linux (the platforms whose stores sync files).");

                return;
            }

            #if UNITY_EDITOR
            if (!Prefs.syncInEditor) return;
            #endif

            if (!ValidateSettings()) return;


            IsActive = true;

            foreach (string key in Prefs.knownKeys) Track(key);


            Application.quitting += OnQuitting;

            #if UNITY_EDITOR
            UnityEditor.EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
            #endif


            LoadFile(force: false);
        }


        private static void OnQuitting()
        {
            quitting = true;

            WriteFile();
        }

        internal static void OnRunnerDestroyed()
        {
            if (quitting) WriteFile();
        }


        #if UNITY_EDITOR
        private static void OnPlayModeStateChanged(UnityEditor.PlayModeStateChange state)
        {
            if (state != UnityEditor.PlayModeStateChange.EnteredEditMode) return;

            WriteFile();

            ResetState();

            OnFileApplied = null;
            OnFileWritten = null;
        }
        #endif


        private static void ResetState()
        {
            Application.quitting -= OnQuitting;

            #if UNITY_EDITOR
            UnityEditor.EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
            #endif


            Prefs = null;
            IsActive = false;
            LoadedFromFile = false;
            FilePath = null;

            trackedKeys.Clear();
            lastWrittenJson = null;

            started = false;
            quitting = false;
            scanErrorLogged = false;
            lastReadWasPlainFallback = false;
        }
        #endregion



        #region Logic

        #region Public API
        #region XML doc
        /// <summary>
        /// Writes the PlayerPrefs into the file right now (it already happens by itself when the game closes). Nothing is written if nothing changed.
        /// </summary>
        /// <returns>Whether the file is up to date.</returns>
        #endregion
        public static bool Save() => WriteFile();

        #region XML doc
        /// <summary>
        /// Loads the file into the PlayerPrefs again, overwriting their current values. Scripts that already read their PlayerPrefs won't notice by themselves.
        /// </summary>
        /// <returns>Whether a file was loaded.</returns>
        #endregion
        public static bool Reload() => IsActive && LoadFile(force: true);


        #region XML doc
        /// <summary>
        /// Makes sure a key gets synced even if it isn't found in the platform's storage. Normally never needed (the native scan finds every key):
        /// it's a safety net in case the scan fails on someone's computer. The Known Keys setting does the same without code.
        /// </summary>
        #endregion
        public static void Track(string key)
        {
            if (!string.IsNullOrEmpty(key)) trackedKeys.Add(key);
        }
        public static void Track(params string[] keys)
        {
            if (keys == null) return;

            foreach (string key in keys) Track(key);
        }

        public static void Untrack(string key)
        {
            if (!string.IsNullOrEmpty(key)) trackedKeys.Remove(key);
        }
        #endregion



        #region Load
        private static bool LoadFile(bool force)
        {
            LoadedFromFile = false;

            if (!TryReadFile(out string fileText, out PlayerPrefsFileData data)) return false;


            string fileHash = Hash(fileText);

            foreach (PlayerPrefsFileEntry entry in data.entries)
                if (entry != null && ShouldSync(entry.key)) Track(entry.key);


            if (!force && Prefs.onlyLoadChangedFile && PlayerPrefs.GetString(FileHashKey, null) == fileHash)
            {
                lastWrittenJson = lastReadWasPlainFallback ? null : PlayerPrefsSnapshot.ToJson(data);

                Log("The file hasn't changed since this computer last synced it, keeping the local PlayerPrefs.");

                return false;
            }


            HashSet<string> fileKeys = new HashSet<string>(StringComparer.Ordinal);
            int applied = 0;

            foreach (PlayerPrefsFileEntry entry in data.entries)
            {
                if (entry == null || !ShouldSync(entry.key)) continue;

                if (PlayerPrefsSnapshot.TryApply(entry))
                {
                    fileKeys.Add(entry.key);
                    applied++;
                }
                else Warning($"Skipped the entry '{entry.key}' in the file, its type ('{entry.type}') or value ('{entry.value}') is invalid.");
            }


            int removed = 0;

            if (Prefs.removeKeysMissingFromFile)
            {
                foreach (string key in CollectKeys())
                {
                    if (fileKeys.Contains(key) || !PlayerPrefs.HasKey(key)) continue;

                    PlayerPrefs.DeleteKey(key);
                    trackedKeys.Remove(key);
                    removed++;
                }
            }


            PlayerPrefs.SetString(FileHashKey, fileHash);
            PlayerPrefs.Save();

            lastWrittenJson = lastReadWasPlainFallback ? null : PlayerPrefsSnapshot.ToJson(data);
            LoadedFromFile = true;

            Log($"Loaded {applied} PlayerPrefs from '{FilePath}'{(removed > 0 ? $" and deleted {removed} that aren't in it" : "")}.");


            try { OnFileApplied?.Invoke(); }
            catch (Exception e) { Error($"An OnFileApplied listener threw: {e}"); }

            return true;
        }


        private static bool TryReadFile(out string fileText, out PlayerPrefsFileData data)
        {
            if (TryReadAndDecode(FilePath, out fileText, out data, out string problem)) return true;

            if (problem == null)
            {
                if (Prefs.keepBackup && TryReadAndDecode(FilePath + BackupExtension, out fileText, out data, out _))
                {
                    Warning("The PlayerPrefs file is missing, loaded its backup instead.");

                    return true;
                }

                Log($"There's no PlayerPrefs file yet ('{FilePath}'), it gets created when the game closes.");

                return false;
            }


            string corruptPath = FilePath + CorruptExtension;

            try
            {
                if (File.Exists(corruptPath)) File.Delete(corruptPath);
                File.Move(FilePath, corruptPath);
            }
            catch (Exception e) { Warning($"Couldn't rename the damaged file to {CorruptExtension}: {e.Message}"); }


            if (Prefs.keepBackup && TryReadAndDecode(FilePath + BackupExtension, out fileText, out data, out _))
            {
                Warning($"The PlayerPrefs file couldn't be read ({problem}). Loaded its backup instead, the damaged file was kept as {CorruptExtension}.");

                return true;
            }

            Error($"The PlayerPrefs file couldn't be read ({problem}), the local PlayerPrefs are kept. The damaged file was kept as {CorruptExtension}.");

            return false;
        }

        private static bool TryReadAndDecode(string path, out string fileText, out PlayerPrefsFileData data, out string problem)
        {
            fileText = null;
            data = null;
            problem = null;
            lastReadWasPlainFallback = false;

            if (!File.Exists(path)) return false;


            try
            {
                fileText = File.ReadAllText(path, Encoding.UTF8);

                data = PlayerPrefsSnapshot.FromJson(Decode(fileText));

                return true;
            }
            catch (Exception e)
            {
                problem = e.Message;

                return false;
            }
        }
        #endregion



        #region Write
        private static bool WriteFile()
        {
            if (!IsActive) return false;


            try
            {
                PlayerPrefs.Save();


                PlayerPrefsFileData data = PlayerPrefsSnapshot.Capture(CollectKeys(), out List<string> unreadable);

                foreach (string key in unreadable) Warning($"Couldn't work out the type of the PlayerPref '{key}', it was left out of the file.");

                foreach (PlayerPrefsFileEntry entry in data.entries) Track(entry.key);


                string json = PlayerPrefsSnapshot.ToJson(data);

                if (json == lastWrittenJson && File.Exists(FilePath)) return true;


                string fileText = Encode(json);

                WriteAtomically(FilePath, fileText);


                lastWrittenJson = json;

                PlayerPrefs.SetString(FileHashKey, Hash(fileText));
                PlayerPrefs.Save();

                Log($"Wrote {data.entries.Count} PlayerPrefs to '{FilePath}'.");


                try { OnFileWritten?.Invoke(FilePath); }
                catch (Exception e) { Error($"An OnFileWritten listener threw: {e}"); }

                return true;
            }
            catch (Exception e)
            {
                Error($"Couldn't write the PlayerPrefs file, the previous one was kept. {e}");

                return false;
            }
        }


        private static void WriteAtomically(string path, string text)
        {
            string directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);


            string tempPath = path + TempExtension;
            File.WriteAllText(tempPath, text, new UTF8Encoding(false));

            if (!File.Exists(path))
            {
                File.Move(tempPath, path);
                return;
            }


            string backupPath = Prefs.keepBackup ? path + BackupExtension : null;

            try
            {
                if (backupPath != null && File.Exists(backupPath)) File.Delete(backupPath);

                File.Replace(tempPath, path, backupPath);
            }
            catch (Exception e) when (e is PlatformNotSupportedException || e is IOException || e is UnauthorizedAccessException)
            {
                if (backupPath != null) File.Copy(path, backupPath, true);

                File.Delete(path);
                File.Move(tempPath, path);
            }
        }
        #endregion



        #region Keys
        private static List<string> CollectKeys()
        {
            HashSet<string> keys = new HashSet<string>(trackedKeys, StringComparer.Ordinal);


            if (Prefs.scanNativeStorage)
            {
                keys.UnionWith(NativePlayerPrefsKeys.GetKeys(out string scanError));

                if (scanError != null && !scanErrorLogged)
                {
                    scanErrorLogged = true;

                    Warning($"Couldn't read the platform's PlayerPrefs storage, only tracked keys are synced. {scanError}");
                }
            }


            List<string> result = new List<string>();

            foreach (string key in keys)
                if (ShouldSync(key)) result.Add(key);

            return result;
        }

        private static bool ShouldSync(string key)
        {
            if (string.IsNullOrEmpty(key) || key.StartsWith(InternalKeyPrefix, StringComparison.Ordinal)) return false;


            if (HasAnyPrefix(Prefs.includedKeyPrefixes) && !MatchesAnyPrefix(key, Prefs.includedKeyPrefixes)) return false;

            return !MatchesAnyPrefix(key, Prefs.excludedKeyPrefixes);
        }

        private static bool HasAnyPrefix(List<string> prefixes)
        {
            if (prefixes == null) return false;

            foreach (string prefix in prefixes)
                if (!string.IsNullOrEmpty(prefix)) return true;

            return false;
        }

        private static bool MatchesAnyPrefix(string key, List<string> prefixes)
        {
            if (prefixes == null) return false;

            foreach (string prefix in prefixes)
                if (!string.IsNullOrEmpty(prefix) && key.StartsWith(prefix, StringComparison.Ordinal)) return true;

            return false;
        }
        #endregion



        #region Encryption
        private static string Encode(string json)
        {
            if (Prefs.customEncryptor != null)
            {
                string encrypted = Prefs.customEncryptor.Encrypt(json);

                if (string.IsNullOrEmpty(encrypted)) throw new InvalidOperationException($"The custom encryptor '{Prefs.customEncryptor.name}' returned nothing.");

                return encrypted;
            }


            switch (Prefs.encryption)
            {
                case PlayerPrefsFileEncryption.Base64: return BASE64_Encryption.EncryptString(json, addPrefix: true);
                case PlayerPrefsFileEncryption.AES: return AES_Encryption.EncryptString(json, Prefs.aesKey, addPrefix: true);

                default: return json;
            }
        }

        private static string Decode(string fileText)
        {
            if (Prefs.customEncryptor == null && Prefs.encryption == PlayerPrefsFileEncryption.None) return fileText;


            string json = null;
            string failure = null;

            try
            {
                if (Prefs.customEncryptor != null) json = Prefs.customEncryptor.Decrypt(fileText);
                else if (Prefs.encryption == PlayerPrefsFileEncryption.Base64) json = BASE64_Encryption.DecryptString(fileText, checkPrefix: true);
                else json = AES_Encryption.DecryptString(fileText, Prefs.aesKey, checkPrefix: true);
            }
            catch (Exception e) { failure = e.Message; }

            if (json != null) return json;


            if (Prefs.acceptUnencryptedFile && fileText.TrimStart().StartsWith("{", StringComparison.Ordinal))
            {
                Log("The file isn't encrypted, loading it as plain json (Accept Unencrypted File is on). It gets encrypted the next time it's written.");

                lastReadWasPlainFallback = true;

                return fileText;
            }

            throw new InvalidOperationException($"It couldn't be decrypted ({failure ?? "it isn't in the expected format"}). Wrong key, or encryption settings that don't match the ones that wrote it?");
        }
        #endregion



        #region Helpers
        private static bool ValidateSettings()
        {
            if (Prefs.filePathsAsset == null)
            {
                Error("No CustomFilePathsAsset is assigned in Preferences > SHUU > PlayerPrefs Sync, the sync is off.");

                return false;
            }


            string fileName = string.IsNullOrWhiteSpace(Prefs.fileName) ? "PlayerPrefs.dat" : Prefs.fileName.Trim();

            FilePath = Prefs.filePathsAsset.GetPath(Prefs.filePath_ID, fileName, ensureExists: true);

            if (string.IsNullOrEmpty(FilePath))
            {
                Error($"The paths asset '{Prefs.filePathsAsset.name}' has no '{Prefs.filePath_ID}' path, the sync is off.");

                return false;
            }


            if (Prefs.customEncryptor == null && Prefs.encryption == PlayerPrefsFileEncryption.AES && !IsValidAesKey(Prefs.aesKey))
            {
                Error("AES encryption is on but the AES key isn't valid (it has to be a base64 AES key, generate one in the preferences). The sync is off, so nothing gets written unencrypted.");

                FilePath = null;

                return false;
            }

            return true;
        }

        internal static bool IsValidAesKey(string key)
        {
            if (string.IsNullOrWhiteSpace(key)) return false;

            try
            {
                int length = Convert.FromBase64String(key).Length;

                return length == 16 || length == 24 || length == 32;
            }
            catch (FormatException) { return false; }
        }


        private static string Hash(string text)
        {
            using (SHA256 sha = SHA256.Create())
                return Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(text ?? "")));
        }


        private static void Log(string message)
        {
            if (Prefs != null && Prefs.debugLogEmission) Debug.Log($"{LogPrefix} {message}");
        }
        private static void Warning(string message)
        {
            if (Prefs == null || Prefs.warningLogEmission) Debug.LogWarning($"{LogPrefix} {message}");
        }
        private static void Error(string message)
        {
            if (Prefs == null || Prefs.errorLogEmission) Debug.LogError($"{LogPrefix} {message}");
        }
        #endregion

        #endregion
    }
}
