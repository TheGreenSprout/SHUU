using UnityEngine;

namespace SHUU.UserSide.Addons.PlayerPrefsSync
{
    [AddComponentMenu("")]
    internal sealed class PlayerPrefsSyncRunner : MonoBehaviour
    {
        #region Variables
        private static PlayerPrefsSyncRunner instance;



        private float autoSaveTimer;
        #endregion




        #region Main
        internal static void Create()
        {
            if (instance != null) return;

            GameObject obj = new GameObject("[SHUU PlayerPrefsSync]") {
                hideFlags = HideFlags.HideInHierarchy | HideFlags.NotEditable
            };
            DontDestroyOnLoad(obj);
            instance = obj.AddComponent<PlayerPrefsSyncRunner>();
        }


        private void OnDestroy()
        {
            if (instance != this) return;

            instance = null;
            SHUU_PlayerPrefsSync.OnRunnerDestroyed();
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (!hasFocus && SHUU_PlayerPrefsSync.Prefs != null && SHUU_PlayerPrefsSync.Prefs.saveOnFocusLost) SHUU_PlayerPrefsSync.Save();
        }


        private void Update()
        {
            SHUUPreferences_PlayerPrefsSync prefs = SHUU_PlayerPrefsSync.Prefs;
            if (prefs == null || prefs.autoSaveIntervalSeconds <= 0f) return;

            autoSaveTimer += Time.unscaledDeltaTime;
            if (autoSaveTimer < prefs.autoSaveIntervalSeconds) return;
            autoSaveTimer = 0f;

            SHUU_PlayerPrefsSync.Save();
        }
        #endregion
    }
}
