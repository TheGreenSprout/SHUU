using System.Collections.Generic;
using System.IO;
using UnityEngine;

using SHUU.Utils.Helpers.ScriptableObjects;
using SHUU.UserSide.Commons;

namespace SHUU.InnerWorkings
{
    public static class SHUU_PackageUtils
    {
        #region Variables
        private static CustomFilePathsAsset _pathsAsset = null;
        public static CustomFilePathsAsset PathsAsset
        {
            get
            {
                if (_pathsAsset == null) _pathsAsset = Resources.Load<CustomFilePathsAsset>("SHUUResources/SHUU_CustomFilePathsAsset");

                return _pathsAsset;
            }
        }


        private static readonly HashSet<string> WarnedMissingPaths = new();


        private static ScriptableObjectLoader _scriptableObjectLoader = null;
        public static ScriptableObjectLoader ScriptableObjectLoader
        {
            get
            {
                if (_scriptableObjectLoader == null) _scriptableObjectLoader = Resources.Load<ScriptableObjectLoader>("SHUUResources/ScriptableObjectLoader_Asset");

                return _scriptableObjectLoader;
            }
        }
        #endregion




        #region Main
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _pathsAsset = null;
            _scriptableObjectLoader = null;
            WarnedMissingPaths.Clear();
        }
        #endregion



        #region Logic
        public static string GetPath(string id, string endPoint = null) => PathsAsset.GetPath(id, endPoint, true);


        public static string ResolveFilePath(string folder, CustomFilePathsAsset pathsAsset, string pathID, string fileName, string owner)
        {
            if (!string.IsNullOrEmpty(folder)) return Path.Combine(Application.persistentDataPath, folder, fileName);


            CustomFilePathsAsset asset = pathsAsset != null ? pathsAsset : PathsAsset;

            if (asset != null && asset.HasPath(pathID)) return asset.GetPath(pathID, fileName, true);

            if (WarnedMissingPaths.Add($"{owner}|{pathID}"))
                Debug.LogWarning($"{owner}: The paths asset '{(asset != null ? asset.name : "none")}' has no '{pathID}' path, so the file goes straight into Application.persistentDataPath.");

            return Path.Combine(Application.persistentDataPath, fileName);
        }

        
        #if UNITY_EDITOR
        public static void TrackScriptableObject(ScriptableObject obj) => ScriptableObjectLoader.Track(obj);
        #endif
        #endregion
    }
}
