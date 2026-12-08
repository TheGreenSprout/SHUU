#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SHUU._Editor.Utils
{
    [InitializeOnLoad]
    internal static class InputMonitorCleaner
    {
        #region Variables
        private const BindingFlags Flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

        private const string ErrorSignature = "thrown from state change monitor 'InputActionState'";


        private static readonly Type ManagerType = typeof(InputAction).Assembly.GetType("UnityEngine.InputSystem.InputManager");
        private static readonly Type StateType = typeof(InputAction).Assembly.GetType("UnityEngine.InputSystem.InputActionState");
        private static readonly Type DeviceMonitorsType = ManagerType?.GetNestedType("StateChangeMonitorsForDevice", Flags);
        private static readonly Type ListenerType = ManagerType?.GetNestedType("StateChangeMonitorListener", Flags);

        private static readonly FieldInfo ManagerField = typeof(UnityEngine.InputSystem.InputSystem).GetField("s_Manager", Flags);
        private static readonly FieldInfo MonitorsField = ManagerType?.GetField("m_StateChangeMonitors", Flags);
        private static readonly MethodInfo RemoveMethod = ManagerType?.GetMethod("RemoveStateChangeMonitor", Flags);

        private static readonly FieldInfo ListenersField = DeviceMonitorsType?.GetField("listeners", Flags);
        private static readonly PropertyInfo CountProperty = DeviceMonitorsType?.GetProperty("count", Flags);

        private static readonly FieldInfo ControlField = ListenerType?.GetField("control", Flags);
        private static readonly FieldInfo MonitorField = ListenerType?.GetField("monitor", Flags);
        private static readonly FieldInfo IndexField = ListenerType?.GetField("monitorIndex", Flags);

        private static readonly FieldInfo MapsField = StateType?.GetField("maps", Flags);
        private static readonly PropertyInfo MapCountProperty = StateType?.GetProperty("totalMapCount", Flags);
        private static readonly PropertyInfo ControlCountProperty = StateType?.GetProperty("totalControlCount", Flags);
        private static readonly PropertyInfo BindingCountProperty = StateType?.GetProperty("totalBindingCount", Flags);


        private static bool Supported => ManagerField != null && MonitorsField != null && RemoveMethod != null && ListenersField != null && CountProperty != null && ControlField != null && MonitorField != null && IndexField != null && MapsField != null && MapCountProperty != null && ControlCountProperty != null && BindingCountProperty != null;

        private static bool sweepQueued;
        #endregion




        #region Main
        static InputMonitorCleaner()
        {
            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;

            Application.logMessageReceived -= OnLog;
            Application.logMessageReceived += OnLog;
        }


        private static void OnPlayModeChanged(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.EnteredPlayMode) Sweep();
        }

        private static void OnLog(string message, string stackTrace, LogType type)
        {
            if (sweepQueued || type != LogType.Error || !message.Contains(ErrorSignature)) return;

            sweepQueued = true;
            EditorApplication.delayCall += Sweep;
        }
        #endregion



        #region Logic
        private static void Sweep()
        {
            sweepQueued = false;

            if (!Application.isPlaying || !Supported) return;

            object manager = ManagerField.GetValue(null);
            if (manager == null || MonitorsField.GetValue(manager) is not Array devices) return;


            var stale = new List<(InputControl control, object monitor, long index)>();

            foreach (object device in devices)
            {
                if (device == null || ListenersField.GetValue(device) is not Array listeners) continue;

                int count = Math.Min((int)CountProperty.GetValue(device), listeners.Length);

                for (int i = 0; i < count; i++)
                {
                    object listener = listeners.GetValue(i);
                    object monitor = MonitorField.GetValue(listener);

                    if (monitor == null || monitor.GetType() != StateType) continue;

                    long index = (long)IndexField.GetValue(listener);
                    if (!IsStale(monitor, index)) continue;

                    stale.Add(((InputControl)ControlField.GetValue(listener), monitor, index));
                }
            }

            if (stale.Count == 0) return;


            foreach (var (control, monitor, index) in stale)
                RemoveMethod.Invoke(manager, new object[] { control, monitor, index });

            Debug.LogWarning($"SHUU: Removed {stale.Count} stale Input System monitor(s) left by a destroyed action state: {string.Join(", ", stale.Select(entry => $"{entry.control?.path} ({Describe(entry.monitor, entry.index)})").Distinct())}");
        }


        private static bool IsStale(object state, long index)
        {
            int control = (int)(index & 0xffffff);
            int binding = (int)((index >> 24) & 0xffff);
            int map = (int)((index >> 40) & 0xff);

            return map >= (int)MapCountProperty.GetValue(state) || control >= (int)ControlCountProperty.GetValue(state) || binding >= (int)BindingCountProperty.GetValue(state);
        }

        private static string Describe(object state, long index)
        {
            int binding = (int)((index >> 24) & 0xffff);
            int mapIndex = (int)((index >> 40) & 0xff);

            if (MapsField.GetValue(state) is not InputActionMap[] maps || mapIndex >= maps.Length || maps[mapIndex] == null) return "unknown map";


            InputActionMap map = maps[mapIndex];

            int local = binding - maps.Take(mapIndex).Sum(other => other?.bindings.Count ?? 0);
            string action = local >= 0 && local < map.bindings.Count ? map.bindings[local].action : null;

            return string.IsNullOrEmpty(action) ? $"{AssetName(map.asset)}/{map.name}" : $"{AssetName(map.asset)}/{map.name}/{action}";
        }

        private static string AssetName(InputActionAsset asset)
        {
            if (ReferenceEquals(asset, null)) return "standalone";

            return asset != null ? asset.name : "destroyed asset";
        }
        #endregion
    }
}
#endif
