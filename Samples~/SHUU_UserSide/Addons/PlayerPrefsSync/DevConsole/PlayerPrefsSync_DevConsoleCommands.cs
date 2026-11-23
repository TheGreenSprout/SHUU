using UnityEngine;

using SHUU.Utils.Developer.Console;

namespace SHUU.UserSide.Addons.PlayerPrefsSync
{
    public class PlayerPrefsSync_DevConsoleCommands : MonoBehaviour
    {
        #region Variables
        private static CommandReturn NotRunning() => CommandReturn.Red("The PlayerPrefs sync isn't running (see Preferences > SHUU > PlayerPrefs Sync).");
        #endregion




        #region Commands
        [DevConsoleCommand("syncprefs", "Writes all player prefs into the PlayerPrefs sync file now", "Debug")]
        public static CommandReturn SyncPrefs()
        {
            if (!SHUU_PlayerPrefsSync.IsActive) return NotRunning();

            return SHUU_PlayerPrefsSync.Save()
                ? CommandReturn.Green($"PlayerPrefs written to {SHUU_PlayerPrefsSync.FilePath}")
                : CommandReturn.Red("The PlayerPrefs file couldn't be written (check the console).");
        }


        [DevConsoleCommand("reloadprefs", "Loads the PlayerPrefs sync file into the player prefs (overwrites them)", "Debug")]
        public static CommandReturn ReloadPrefs()
        {
            if (!SHUU_PlayerPrefsSync.IsActive) return NotRunning();

            return SHUU_PlayerPrefsSync.Reload()
                ? CommandReturn.Green("PlayerPrefs loaded from the file.")
                : CommandReturn.Red("No PlayerPrefs file could be loaded (check the console).");
        }
        

        [DevConsoleCommand("prefsfile", "Shows where the PlayerPrefs sync file is", "Debug")]
        public static CommandReturn PrefsFile()
        {
            if (!SHUU_PlayerPrefsSync.IsActive) return NotRunning();

            return CommandReturn.Green(SHUU_PlayerPrefsSync.FilePath);
        }
        #endregion
    }
}
