using UnityEngine;
using System.Collections.Generic;
using UnityEngine.Events;
using System;
using UnityEngine.SceneManagement;

using SHUU.Utils.SceneManagement;

using static SHUU.Utils.Helpers.HandyFunctions;

namespace SHUU.Utils.SettingsSystem
{
    public class PersistantSettings_Handler : MonoBehaviour
    {
        #region Variables
        [SerializeField] private List<SettingsUpdate> settingsUpdate = new();
        private Dictionary<SettingsAtlas, Dictionary<string, UnityEvent<SettingsAtlas, string, string>>> settingsUpdate_dict = new();
        #endregion




        #region Main
        private void Awake()
        {
            BuildDictionary();

            if (settingsUpdate_dict == null) return;

            foreach (var settings in settingsUpdate_dict.Keys)
                if (settings != null) settings.onSettingsChanged += SettingsUpdate;

            SceneLoader.OnSceneLoaded += OnSceneLoaded;

            RunUpdates(item => item.updateOnFirstStart);
        }

        private void OnDestroy()
        {
            if (settingsUpdate_dict == null) return;

            foreach (var settings in settingsUpdate_dict.Keys)
                if (settings != null) settings.onSettingsChanged -= SettingsUpdate;

            SceneLoader.OnSceneLoaded -= OnSceneLoaded;
        }


        private void OnSceneLoaded(Scene scene, LoadSceneMode mode) => RunUpdates(item => item.updateOnSceneChange);


        private void SettingsUpdate(SettingsAtlas data, string mapName, string fieldKey)
        {
            if (settingsUpdate_dict == null) BuildDictionary();
            if (data == null) return;

            if (mapName == null || fieldKey == null)
            {
                RunUpdates(data, mapName);
                return;
            }

            string key = CompositeKey(mapName, fieldKey);
            if (!settingsUpdate_dict.ContainsKey(data) || !settingsUpdate_dict[data].ContainsKey(key)) return;

            settingsUpdate_dict[data][key].Invoke(data, mapName, fieldKey);
        }
        #endregion




        #region Logic
        private void BuildDictionary()
        {
            settingsUpdate_dict = new();

            if (settingsUpdate == null) return;
            settingsUpdate.Clean();

            foreach (var update in settingsUpdate)
            {
                if (update.settingsData == null || update.maps == null) continue;

                if (!settingsUpdate_dict.ContainsKey(update.settingsData))
                    settingsUpdate_dict[update.settingsData] = new();

                var dict = settingsUpdate_dict[update.settingsData];

                foreach (var map in update.maps)
                {
                    if (map.items == null) continue;

                    foreach (var item in map.items)
                        dict[CompositeKey(map.mapName, item.field)] = item.updateEvent;
                }
            }
        }

        private static string CompositeKey(string mapName, string fieldKey) => $"{mapName}\0{fieldKey}";


        private void RunUpdates(SettingsAtlas data, string mapName)
        {
            if (settingsUpdate == null) return;

            foreach (var update in settingsUpdate)
            {
                if (update.settingsData != data || update.maps == null) continue;

                foreach (var map in update.maps)
                {
                    if (map.items == null || (mapName != null && map.mapName != mapName)) continue;

                    foreach (var item in map.items)
                        item.updateEvent?.Invoke(data, map.mapName, item.field);
                }
            }
        }

        private void RunUpdates(Func<SettingsUpdate_Item, bool> predicate)
        {
            if (settingsUpdate == null) return;

            foreach (var update in settingsUpdate)
            {
                if (update.settingsData == null || update.maps == null) continue;

                foreach (var map in update.maps)
                {
                    if (map.items == null) continue;

                    foreach (var item in map.items)
                    {
                        if (item.updateEvent == null || !predicate(item)) continue;

                        item.updateEvent.Invoke(update.settingsData, map.mapName, item.field);
                    }
                }
            }
        }
        #endregion
    }




    #region Helper classes
    [Serializable]
    public class SettingsUpdate
    {
        public SettingsAtlas settingsData;

        public List<SettingsUpdate_Map> maps;
    }


    [Serializable]
    public class SettingsUpdate_Map
    {
        public string mapName;

        public List<SettingsUpdate_Item> items;
    }


    [Serializable]
    public class SettingsUpdate_Item
    {
        public string field;

        public bool updateOnFirstStart = true;
        public bool updateOnSceneChange = false;

        public UnityEvent<SettingsAtlas, string, string> updateEvent;
    }
    #endregion
}
