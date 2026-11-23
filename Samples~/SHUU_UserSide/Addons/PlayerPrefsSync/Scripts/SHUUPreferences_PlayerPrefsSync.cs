using System.Collections.Generic;
using UnityEngine;

using SHUU.Utils.Helpers.ScriptableObjects;
using SHUU.InnerWorkings.Preferences;

namespace SHUU.UserSide.Addons.PlayerPrefsSync
{
    public sealed class SHUUPreferences_PlayerPrefsSync : PreferencesBase<SHUUPreferences_PlayerPrefsSync>
    {
        #region Preferences

        #region General
        [Tooltip("Mirrors the PlayerPrefs into a file: the file is loaded into the PlayerPrefs before anything else runs, and the PlayerPrefs are written into it when the game closes.\nFor stores that only sync files (like Steam Cloud). Runs on Windows, macOS and Linux; on other platforms it stays off.")]
        public bool syncEnabled = true;

        [Tooltip("Also sync while playing in the editor. The editor has its own PlayerPrefs (separate from a build's), but it reads and writes the same file a build on this computer would.")]
        public bool syncInEditor = true;
        #endregion



        #region File
        [Tooltip("The paths asset the file location comes from. The addon comes with its own (PlayerPrefsSync_CustomFilePathsAsset), but any paths asset works (like the saving system's, to keep every path in one place).")]
        public CustomFilePathsAsset filePathsAsset;

        [Tooltip("Id of the folder (inside the paths asset) where the file goes.")]
        public string filePath_ID = "PlayerPrefs";

        [Tooltip("Name of the file. Point your cloud sync (like Steam Auto-Cloud) at it.")]
        public string fileName = "PlayerPrefs.dat";

        [Tooltip("Keeps the previous version of the file as <name>.bak, and loads it if the main one is damaged.")]
        public bool keepBackup = true;
        #endregion



        #region Keys
        [Tooltip("Unity can't list the PlayerPrefs that exist, so the sync reads the platform's own storage to find them: the registry on Windows, CFPreferences on macOS, the prefs file on Linux.\n" +
                 "That's what lets plain PlayerPrefs calls get synced. Without it, only keys already in the file, the Known Keys below and keys passed to SHUU_PlayerPrefsSync.Track are synced.")]
        public bool scanNativeStorage = true;

        [Tooltip("Keys that are always synced if they exist, even if the native scan doesn't find them. Normally not needed: it's a safety net in case the scan fails on someone's computer.")]
        public List<string> knownKeys = new List<string>();

        [Tooltip("If any are set, only keys that start with one of these are synced. Empty = every key.")]
        public List<string> includedKeyPrefixes = new List<string>();

        [Tooltip("Keys that start with any of these are never synced. The defaults are keys the engine and the OS write by themselves (resolution, fullscreen, quality level, analytics ids, macOS window positions): those belong to each computer.")]
        public List<string> excludedKeyPrefixes = new List<string>
        {
            "Screenmanager", "UnityGraphicsQuality", "UnitySelectMonitor", "unity.",
            "NSWindow", "NSNav", "NSSplitView", "NSTableView", "NSOutlineView", "NSToolbar", "NSStatusItem", "AppleLanguages", "AppleLocale", "ApplePersistence"
        };


        [Tooltip("When the file gets loaded, synced keys that aren't in it are deleted. That way a key deleted on another computer gets deleted here too, instead of coming back.")]
        public bool removeKeysMissingFromFile = true;

        [Tooltip("Only load the file if it changed since this computer last wrote or loaded it.\n" +
                 "If the game crashed, the file wasn't written but the PlayerPrefs may have changed: this keeps those newer PlayerPrefs instead of overwriting them with the older file. A file that came from another computer is always loaded.")]
        public bool onlyLoadChangedFile = true;
        #endregion



        #region Auto save
        [Tooltip("Also writes the file when the game window loses focus (alt-tab, or the app going to the background on mobile).")]
        public bool saveOnFocusLost = false;

        [Tooltip("Also writes the file when the game gets paused by the system (mobile apps going to the background, where quitting isn't detected).")]
        public bool saveOnPause = true;

        [Tooltip("Also writes the file every X seconds (only if something changed). 0 = off.")]
        [Min(0f)] public float autoSaveIntervalSeconds = 0f;
        #endregion



        #region Encryption
        [Tooltip("None: plain json.\nBase64: unreadable at a glance, but trivial to decode (obfuscation, not encryption).\nAES: AES-256 with the key below.")]
        public Encryption encryption = Encryption.None;

        [Tooltip("Base64 AES-256 key (generate one with the button below). Files written with one key can't be read with another.\n" +
                 "The key ships inside the build, so this stops players from casually reading or editing the file, not a determined one.")]
        public string aesKey = "";

        [Tooltip("Optional: your own encryption. If set, it's used instead of the option above. Create a class that inherits PlayerPrefsFileEncryptor, make an asset of it and drop it here.")]
        public PlayerPrefsFileEncryptor customEncryptor;

        [Tooltip("If the file can't be decrypted but is plain json, load it anyway (for when encryption gets turned on after release, so existing players keep their prefs).\n" +
                 "Off: a plain file is treated as damaged, so players can't swap in an edited plain file.")]
        public bool acceptUnencryptedFile = false;
        #endregion



        #region Logs
        public bool debugLogEmission = false;
        public bool warningLogEmission = true;
        public bool errorLogEmission = true;
        #endregion

        #endregion




        #region Encryption enum
        public enum Encryption
        {
            None,
            Base64,
            AES
        }
        #endregion
    }
}
