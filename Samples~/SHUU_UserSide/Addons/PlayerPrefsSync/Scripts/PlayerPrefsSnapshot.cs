using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace SHUU.UserSide.Addons.PlayerPrefsSync
{
    #region Snapshot
    internal static class PlayerPrefsSnapshot
    {
        #region Variables
        public const int FormatVersion = 1;


        public const string TypeInt = "int";
        public const string TypeFloat = "float";
        public const string TypeString = "string";


        private const string StringProbeA = "#SHUU_PROBE_A#7f3c1e#";
        private const string StringProbeB = "#SHUU_PROBE_B#7f3c1e#";
        #endregion




        #region Logic

        #region Read
        public static bool TryRead(string key, out PlayerPrefsFileEntry entry)
        {
            entry = null;
            if (string.IsNullOrEmpty(key) || !PlayerPrefs.HasKey(key)) return false;


            int intValue = PlayerPrefs.GetInt(key, 0);
            if (intValue == PlayerPrefs.GetInt(key, 1))
            {
                entry = new PlayerPrefsFileEntry(key, TypeInt, intValue.ToString(CultureInfo.InvariantCulture));
                return true;
            }

            float floatValue = PlayerPrefs.GetFloat(key, 0f);
            if (floatValue.Equals(PlayerPrefs.GetFloat(key, 1f)))
            {
                entry = new PlayerPrefsFileEntry(key, TypeFloat, floatValue.ToString("G9", CultureInfo.InvariantCulture));
                return true;
            }

            string stringValue = PlayerPrefs.GetString(key, StringProbeA);
            if (stringValue == PlayerPrefs.GetString(key, StringProbeB))
            {
                entry = new PlayerPrefsFileEntry(key, TypeString, stringValue);
                return true;
            }

            return false;
        }

        public static PlayerPrefsFileData Capture(IEnumerable<string> keys, out List<string> unreadable)
        {
            PlayerPrefsFileData data = new PlayerPrefsFileData();
            unreadable = new List<string>();

            foreach (string key in keys)
            {
                if (TryRead(key, out PlayerPrefsFileEntry entry)) data.entries.Add(entry);
                else if (!string.IsNullOrEmpty(key) && PlayerPrefs.HasKey(key)) unreadable.Add(key);
            }

            data.entries.Sort((a, b) => string.CompareOrdinal(a.key, b.key));

            return data;
        }
        #endregion


        #region Write
        public static bool TryApply(PlayerPrefsFileEntry entry)
        {
            if (entry == null || string.IsNullOrEmpty(entry.key)) return false;


            switch (entry.type)
            {
                case TypeInt:
                    if (!int.TryParse(entry.value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int intValue)) return false;

                    PlayerPrefs.SetInt(entry.key, intValue);
                    return true;

                case TypeFloat:
                    if (!float.TryParse(entry.value, NumberStyles.Float, CultureInfo.InvariantCulture, out float floatValue)) return false;

                    PlayerPrefs.SetFloat(entry.key, floatValue);
                    return true;

                case TypeString:
                    PlayerPrefs.SetString(entry.key, entry.value ?? "");
                    return true;

                default:
                    return false;
            }
        }
        #endregion


        #region Serialization
        public static string ToJson(PlayerPrefsFileData data) => JsonUtility.ToJson(data, true);
        
        public static PlayerPrefsFileData FromJson(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) throw new FormatException("The file is empty.");


            PlayerPrefsFileData data;

            try { data = JsonUtility.FromJson<PlayerPrefsFileData>(json); }
            catch (Exception e) { throw new FormatException($"The file isn't valid json ({e.Message})."); }

            if (data == null || data.entries == null) throw new FormatException("The file has no entries list.");

            if (data.version > FormatVersion) throw new FormatException($"The file was written by a newer version of the sync (format {data.version}, this one reads up to {FormatVersion}).");


            return data;
        }
        #endregion

        #endregion
    }
    #endregion





    #region Data classes
    [Serializable]
    internal sealed class PlayerPrefsFileData
    {
        #region Variables
        public int version = PlayerPrefsSnapshot.FormatVersion;

        public List<PlayerPrefsFileEntry> entries = new List<PlayerPrefsFileEntry>();
        #endregion
    }




    [Serializable]
    internal sealed class PlayerPrefsFileEntry
    {
        #region Variables
        public string key;
        public string type;
        public string value;
        #endregion



        #region Main
        public PlayerPrefsFileEntry() { }

        public PlayerPrefsFileEntry(string key, string type, string value)
        {
            this.key = key;
            this.type = type;
            this.value = value;
        }
        #endregion
    }
    #endregion
}
