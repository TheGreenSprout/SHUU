#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

using SHUU.UserSide.Addons.PlayerPrefsSync;
using SHUU.Utils.Data;
using SHUU.Utils.Helpers;
using SHUU.Utils.Helpers.ScriptableObjects;

using static SETB.EditorGUI_Base;
using static SETB.EditorHelpers;
using static SETB.HandyEditorFunctions;

namespace SHUU._Editor.InnerWorkings.Preferences
{
    using PlayerPrefsFileEncryption = SHUUPreferences_PlayerPrefsSync.Encryption;


    internal class SHUUPreferences_PlayerPrefsSyncProvider : PreferencesProviderBase<SHUUPreferences_PlayerPrefsSyncProvider, SHUUPreferences_PlayerPrefsSync>
    {
        #region Variables
        private const string DefaultPathsAssetName = "PlayerPrefsSync_CustomFilePathsAsset";


        private bool searchedForAsset;
        private bool assetExists;



        #region Override points
        protected override SHUUPreferences_PlayerPrefsSync Preferences() => SHUUPreferences_PlayerPrefsSync.Instance;
        #endregion

        #endregion




        #region Main
        [SettingsProvider]
        public static SettingsProvider CreateProvider() => CreateProviderInstance("PlayerPrefs Sync");

        public SHUUPreferences_PlayerPrefsSyncProvider(string path, SettingsScope scope) : base(path, scope) { }


        public override void OnActivate(string searchContext, VisualElement rootElement)
        {
            searchedForAsset = false;

            base.OnActivate(searchContext, rootElement);
        }

        public override void OnGUI(string searchContext)
        {
            if (!AssetExists())
            {
                Space(10);

                DrawHelpBox("PlayerPrefs Sync is off: it doesn't have a preferences asset yet.\n" +
                            "Create it to turn the sync on. You pick the folder; it always ends up inside a Resources folder (at Resources/SHUUResources/Preferences, where the game looks for it) and starts out using the addon's own paths asset.",
                            MessageType.Info);

                DrawButton("Create preferences asset", () => EditorApplication.delayCall += CreateAsset);

                return;
            }


            base.OnGUI(searchContext);
        }


        protected override void Categories(SHUUPreferences_PlayerPrefsSync preferences)
        {
            DrawCategory("General",
                "syncEnabled",
                "syncInEditor");


            DrawCategory("File",
                "filePathsAsset",
                "filePath_ID",
                "fileName",
                "keepBackup");


            DrawCategory("Keys",
                "scanNativeStorage",
                "knownKeys",
                "includedKeyPrefixes",
                "excludedKeyPrefixes",
                "removeKeysMissingFromFile",
                "onlyLoadChangedFile");


            DrawCategory("Auto Save",
                "saveOnFocusLost",
                "saveOnPause",
                "autoSaveIntervalSeconds");


            switch (preferences.encryption)
            {
                case PlayerPrefsFileEncryption.None:
                    DrawCategory("Encryption",
                        "encryption",
                        "customEncryptor",
                        "acceptUnencryptedFile");
                    break;

                case PlayerPrefsFileEncryption.Base64:
                    DrawCategory("Encryption",
                        "encryption",
                        "customEncryptor",
                        "acceptUnencryptedFile");
                    break;

                case PlayerPrefsFileEncryption.AES:
                    DrawCategory("Encryption",
                        () => DrawButton("Generate AES key", () => GenerateAesKey(preferences)),
                        "encryption",
                        "aesKey",
                        "customEncryptor",
                        "acceptUnencryptedFile");
                    break;
            }

            if (preferences != null) Tools(preferences);


            DrawCategory("Logs",
                "debugLogEmission",
                "warningLogEmission",
                "errorLogEmission");
        }
        #endregion



        #region Tools
        private void Tools(SHUUPreferences_PlayerPrefsSync preferences)
        {
            Space(10);

            Vertical(() =>
            {
                DrawLabel("Status", EditorStyles.boldLabel);


                string path = PreviewPath(preferences, out string pathProblem);

                if (pathProblem != null) DrawHelpBox(pathProblem, MessageType.Warning);
                else DrawLabel($"File: {path}", EditorStyles.wordWrappedMiniLabel);


                if (preferences.customEncryptor == null && preferences.encryption == PlayerPrefsFileEncryption.AES && !SHUU_PlayerPrefsSync.IsValidAesKey(preferences.aesKey))
                    DrawHelpBox("AES encryption needs a valid key (generate one below). Until then the sync stays off, so nothing gets written unencrypted.", MessageType.Error);

                if (!IsDesktopTarget(EditorUserBuildSettings.activeBuildTarget))
                    DrawHelpBox($"The active build target ({EditorUserBuildSettings.activeBuildTarget}) isn't Windows, macOS or Linux: builds for it won't run the sync (it still runs in the editor).", MessageType.Info);


                if (Application.isPlaying)
                    DrawLabel(SHUU_PlayerPrefsSync.IsActive ? $"Running ({SHUU_PlayerPrefsSync.TrackedKeys.Count} tracked keys, file loaded this session: {SHUU_PlayerPrefsSync.LoadedFromFile})" : "Not running (check the console for why).", EditorStyles.miniLabel);


                Space(4);

                Horizontal(() => {
                    if (pathProblem == null) DrawButton("Open file folder", () => OpenFolder(path));
                });

                if (Application.isPlaying && SHUU_PlayerPrefsSync.IsActive)
                {
                    Horizontal(() =>
                    {
                        DrawButton("Write file now", () => SHUU_PlayerPrefsSync.Save());
                        DrawButton("Reload file into PlayerPrefs", () => SHUU_PlayerPrefsSync.Reload());
                    });
                }
            }, "box");
        }


        private static string PreviewPath(SHUUPreferences_PlayerPrefsSync preferences, out string problem)
        {
            problem = null;

            if (preferences.filePathsAsset == null)
            {
                problem = $"No paths asset assigned: the sync stays off. Assign one (the addon comes with {DefaultPathsAssetName}).";
                return null;
            }

            if (preferences.filePathsAsset.data == null || !preferences.filePathsAsset.data.Exists(d => d != null && d.id == preferences.filePath_ID))
            {
                problem = $"'{preferences.filePathsAsset.name}' has no path with the id '{preferences.filePath_ID}': the sync stays off. Add it to the paths asset (for example id '{preferences.filePath_ID}', path '{preferences.filePath_ID}').";
                return null;
            }


            string fileName = string.IsNullOrWhiteSpace(preferences.fileName) ? "PlayerPrefs.dat" : preferences.fileName.Trim();

            string path = preferences.filePathsAsset.GetPath(preferences.filePath_ID, fileName);

            if (string.IsNullOrEmpty(path)) problem = "The path couldn't be worked out (check the console).";

            return path;
        }


        private static void GenerateAesKey(SHUUPreferences_PlayerPrefsSync preferences)
        {
            if (!string.IsNullOrEmpty(preferences.aesKey) &&
                !ConfirmCancel_Changes("Replace the AES key?", "Files written with the current key can't be read with the new one (players would lose their synced PlayerPrefs).", agree: "Replace", disagree: "Cancel"))
                return;


            Record(preferences, "Generate AES key");

            preferences.aesKey = AES_Encryption.GenerateKey();

            UtilitySetDirty(preferences);
        }

        private static void OpenFolder(string path)
        {
            string directory = Path.GetDirectoryName(path);

            if (string.IsNullOrEmpty(directory)) return;


            Directory.CreateDirectory(directory);

            if (File.Exists(path)) EditorUtility.RevealInFinder(path);
            else EditorUtility.RevealInFinder(directory);
        }


        private static bool IsDesktopTarget(BuildTarget target) =>
            target == BuildTarget.StandaloneWindows ||
            target == BuildTarget.StandaloneWindows64 ||
            target == BuildTarget.StandaloneOSX ||
            target == BuildTarget.StandaloneLinux64;
        #endregion



        #region Asset creation
        private bool AssetExists()
        {
            if (Preferences() != null) return true;

            if (!searchedForAsset)
            {
                searchedForAsset = true;
                assetExists = GetAllGUIDs<SHUUPreferences_PlayerPrefsSync>().Length > 0;
            }

            return assetExists;
        }


        private void CreateAsset()
        {
            SHUUPreferences_PlayerPrefsSync asset = ScriptableObject.CreateInstance<SHUUPreferences_PlayerPrefsSync>();

            try
            {
                string scriptPath = AssetDatabase.GetAssetPath(MonoScript.FromScriptableObject(asset));

                if (string.IsNullOrEmpty(scriptPath)) throw new InvalidOperationException($"Couldn't find the {nameof(SHUUPreferences_PlayerPrefsSync)} script file.");


                string addonFolder = Normalize(Path.GetDirectoryName(Path.GetDirectoryName(scriptPath)));

                string resourcesPath = Singleton_ScriptableObject<SHUUPreferences_PlayerPrefsSync>.ResourcesPath;

                string subfolder = Normalize(Path.GetDirectoryName(resourcesPath));
                string assetName = Path.GetFileName(resourcesPath);


                string folder = PickFolder(DefaultPickFolder(addonFolder), subfolder, assetName);

                if (folder == null) return;

                string assetPath = $"{folder}/{assetName}.asset";


                EnsureFolder(folder);

                asset.filePathsAsset = FindDefaultPathsAsset(addonFolder);

                AssetDatabase.CreateAsset(asset, assetPath);
                AssetDatabase.SaveAssets();


                searchedForAsset = false;
                Repaint();

                Debug.Log($"[SHUU PlayerPrefsSync] Created the preferences asset at '{assetPath}'.{(asset.filePathsAsset == null ? " No paths asset was found, assign one." : "")}", asset);
            }
            catch (Exception e)
            {
                Debug.LogError($"[SHUU PlayerPrefsSync] Couldn't create the preferences asset: {e}");
            }
            finally
            {
                if (!AssetDatabase.Contains(asset)) UnityEngine.Object.DestroyImmediate(asset);
            }
        }

        private static string PickFolder(string startFolder, string subfolder, string assetName)
        {
            while (true)
            {
                string picked = EditorUtility.OpenFolderPanel("Where should the PlayerPrefs Sync preferences go?", startFolder, "");

                if (string.IsNullOrEmpty(picked)) return null;

                startFolder = picked;


                string relative = ToProjectRelative(picked);
                string folder = relative != null && (relative == "Assets" || relative.StartsWith("Assets/", StringComparison.Ordinal)) ? TargetFolder(relative, subfolder) : null;

                string problem = folder == null ? "Pick a folder inside this project's Assets folder."
                               : folder.Split('/').Contains("Editor") ? "That would put it inside an Editor folder, and Unity leaves Resources folders inside Editor folders out of builds, so the game couldn't load it."
                               : null;

                if (problem != null)
                {
                    if (ConfirmCancel_Changes("Can't use that folder", problem, agree: "Pick again", disagree: "Cancel")) continue;

                    return null;
                }


                bool? choice = ConfirmCancelDiscard_Changes("Create the preferences asset?",
                                                            $"It'll be created at:\n\n{folder}/{assetName}.asset\n\nAny missing folders get created too.",
                                                            agree: "Create", cancel: "Cancel", disagree: "Pick another folder");

                if (choice == true) return folder;
                if (choice == false) return null;
            }
        }

        private static string TargetFolder(string picked, string subfolder)
        {
            string[] parts = string.IsNullOrEmpty(subfolder) ? Array.Empty<string>() : subfolder.Split('/');

            for (int count = parts.Length; count >= 0; count--)
            {
                string tail = count == 0 ? "Resources" : $"Resources/{string.Join("/", parts, 0, count)}";

                if (picked.EndsWith("/" + tail, StringComparison.Ordinal)) return JoinPath(picked.Substring(0, picked.Length - tail.Length) + "Resources", subfolder);
            }

            return JoinPath($"{picked}/Resources", subfolder);
        }

        private static string DefaultPickFolder(string addonFolder)
        {
            string[] candidates =
            {
                $"{addonFolder}/Assets/InnerWorkings",
                addonFolder,
                "Assets"
            };

            return Path.GetFullPath(candidates.First(AssetDatabase.IsValidFolder));
        }

        private static string ToProjectRelative(string absolutePath)
        {
            string projectRoot = Normalize(Path.GetDirectoryName(Application.dataPath)) + "/";
            string path = Normalize(absolutePath).TrimEnd('/');

            return path.StartsWith(projectRoot, StringComparison.OrdinalIgnoreCase) ? path.Substring(projectRoot.Length) : null;
        }

        private static string JoinPath(string folder, string subfolder) => string.IsNullOrEmpty(subfolder) ? folder : $"{folder}/{subfolder}";


        private static CustomFilePathsAsset FindDefaultPathsAsset(string addonFolder)
        {
            CustomFilePathsAsset asset = AssetDatabase.LoadAssetAtPath<CustomFilePathsAsset>($"{addonFolder}/Assets/{DefaultPathsAssetName}.asset");

            if (asset != null) return asset;


            return EnumerateAssets<CustomFilePathsAsset>(DefaultPathsAssetName).FirstOrDefault();
        }


        private static void EnsureFolder(string folder)
        {
            if (AssetDatabase.IsValidFolder(folder)) return;


            string parent = Normalize(Path.GetDirectoryName(folder));

            EnsureFolder(parent);

            AssetDatabase.CreateFolder(parent, Path.GetFileName(folder));
        }

        private static string Normalize(string path) => path?.Replace('\\', '/');
        #endregion
    }
}
#endif
