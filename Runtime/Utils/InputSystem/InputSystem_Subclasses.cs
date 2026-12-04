using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

using SHUU.Utils.Data;
using SHUU.InnerWorkings;
using SHUU.InnerWorkings.Preferences;

namespace SHUU.Utils.InputSystem
{
    #region Enums
    public enum CompositeBindPart
    {
        binding,
        modifier,
        modifier1,
        modifier2
    }
    #endregion




    #region Rebinding
    public enum BindingsPersistMode
    {
        Off,
        Build,
        Always
    }


    public enum RebindConflictMode
    {
        Allow,
        Block,
        Swap
    }


    public class RebindSettings
    {
        public string schemeFilter;

        public RebindConflictMode conflictMode = RebindConflictMode.Allow;
        public Action<string> onConflict;

        public string cancelPath;

        public string clearPath;


        public bool IsClearControl(InputControl control) => !string.IsNullOrEmpty(clearPath) && control != null && InputControlPath.Matches(clearPath, control);
    }


    [Serializable]
    public class BindingsSaveData
    {
        public const int CurrentVersion = 1;

        public int version;
        public List<BindingOverrideData> overrides = new();
        public List<AddedBindingData> addedBindings = new();
    }

    [Serializable]
    public class BindingOverrideData
    {
        public string action;
        public string id;

        public string path;
        public string interactions;
        public string processors;
    }

    [Serializable]
    public class AddedBindingData
    {
        public string action;
        public string id;
        public string path;
        public string groups;

        public string name;
        public bool composite;
        public bool part;
    }


    internal static class BindingsHelper
    {
        #region Saving & Loading
        public static string ToJson(InputActionAsset asset, List<AddedBindingData> added)
        {
            if (asset == null) return string.Empty;


            var data = new BindingsSaveData
            {
                version = BindingsSaveData.CurrentVersion,
                addedBindings = new List<AddedBindingData>(added)
            };

            foreach (InputActionMap map in asset.actionMaps)
            {
                foreach (InputAction action in map.actions)
                {
                    for (int i = 0; i < action.bindings.Count; i++)
                    {
                        InputBinding binding = action.bindings[i];
                        if (!binding.hasOverrides) continue;

                        data.overrides.Add(new BindingOverrideData
                        {
                            action = $"{map.name}/{action.name}",
                            id = binding.id.ToString(),
                            path = binding.overridePath,
                            interactions = binding.overrideInteractions,
                            processors = binding.overrideProcessors
                        });
                    }
                }
            }

            return JsonConvert.SerializeObject(data, Formatting.Indented);
        }

        public static bool FromJson(InputActionAsset asset, List<AddedBindingData> added, string json, string logPrefix)
        {
            if (asset == null || string.IsNullOrEmpty(json)) return false;


            BindingsSaveData data = null;
            try { data = JsonConvert.DeserializeObject<BindingsSaveData>(json); }
            catch (JsonException) { }

            if (data == null || data.version < 1) return FromUnityJson(asset, added, json, logPrefix);


            SetAddedBindings(asset, added, data.addedBindings, logPrefix);

            asset.RemoveAllBindingOverrides();

            if (data.overrides == null) return true;

            foreach (BindingOverrideData saved in data.overrides)
            {
                if (saved == null) continue;

                InputAction action = asset.FindAction(saved.action);
                int index = action != null ? FindBindingIndex(action, saved.id) : -1;

                if (index < 0)
                {
                    if (logPrefix != null) Debug.LogWarning($"{logPrefix}: The saved binding '{saved.id}' of '{saved.action}' isn't in the asset anymore, so its change was skipped.");

                    continue;
                }

                action.ApplyBindingOverride(index, new InputBinding { overridePath = saved.path, overrideInteractions = saved.interactions, overrideProcessors = saved.processors });
            }

            return true;
        }

        private static bool FromUnityJson(InputActionAsset asset, List<AddedBindingData> added, string json, string logPrefix)
        {
            try
            {
                SetAddedBindings(asset, added, null, logPrefix);
                asset.LoadBindingOverridesFromJson(json);

                return true;
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"{logPrefix ?? "SHUU_Input"}: Couldn't read the saved bindings ({exception.Message}).");

                return false;
            }
        }
        #endregion



        #region Files
        public static bool PersistBindings
        {
            get
            {
                SHUUPreferences_InputSystem preferences = SHUUPreferences_InputSystem.Instance;

                if (preferences == null) return false;

                return preferences.persistBindings switch
                {
                    BindingsPersistMode.Always => true,
                    BindingsPersistMode.Build => !Application.isEditor,
                    _ => false
                };
            }
        }


        public static string DefaultFilePath(string suffix = null)
        {
            SHUUPreferences_InputSystem preferences = SHUUPreferences_InputSystem.Instance;

            string fileName = preferences != null && !string.IsNullOrEmpty(preferences.bindingsFileName) ? preferences.bindingsFileName : "InputBindings.json";
            if (!string.IsNullOrEmpty(suffix)) fileName = Path.GetFileNameWithoutExtension(fileName) + suffix + Path.GetExtension(fileName);

            if (preferences == null) return SHUU_PackageUtils.ResolveFilePath(null, null, "InputBindings", fileName, "SHUU_Input");

            return SHUU_PackageUtils.ResolveFilePath(preferences.bindingsFolder, preferences.bindingsFilePathsAsset, preferences.bindingsFilePath_ID, fileName, "SHUU_Input");
        }


        public static bool WriteFile(string path, string json, string logPrefix)
        {
            try
            {
                DataManager.WriteText_ToFile(path, json);

                return true;
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"{logPrefix}: Couldn't save the bindings to '{path}' ({exception.Message}).");

                return false;
            }
        }

        public static bool ReadFile(string path, out string json, string logPrefix)
        {
            json = null;

            try { return DataManager.TryReadText_FromFile(path, out json) && !string.IsNullOrEmpty(json); }
            catch (Exception exception)
            {
                Debug.LogWarning($"{logPrefix}: Couldn't read the bindings file '{path}' ({exception.Message}).");

                return false;
            }
        }
        #endregion



        #region Changing Bindings
        public static void ResetToDefaults(InputActionAsset asset, List<AddedBindingData> added, string mapName)
        {
            if (asset == null) return;


            for (int i = added.Count - 1; i >= 0; i--)
            {
                if (!string.IsNullOrEmpty(mapName) && !added[i].action.StartsWith(mapName + "/", StringComparison.Ordinal)) continue;

                EraseBinding(asset.FindAction(added[i].action), added[i].id);
                added.RemoveAt(i);
            }

            if (string.IsNullOrEmpty(mapName)) asset.RemoveAllBindingOverrides();
            else asset.FindActionMap(mapName)?.RemoveAllBindingOverrides();
        }


        public static int AddBinding(InputActionAsset asset, List<AddedBindingData> added, InputAction action, string controlScheme, string path)
        {
            if (action == null) return -1;


            string groups = GetBindingGroup(asset, controlScheme);
            Guid id = Guid.NewGuid();
            path ??= string.Empty;

            action.AddBinding(new InputBinding { path = path, groups = groups, id = id });

            added.Add(new AddedBindingData
            {
                action = GetActionPath(action),
                id = id.ToString(),
                path = path,
                groups = groups
            });

            return FindBindingIndex(action, id.ToString());
        }

        public static int AddCompositeBinding(InputActionAsset asset, List<AddedBindingData> added, InputAction action, string controlScheme, string composite, IList<string> partNames)
        {
            if (action == null || string.IsNullOrEmpty(composite) || partNames == null || partNames.Count == 0) return -1;


            string groups = GetBindingGroup(asset, controlScheme);
            string actionPath = GetActionPath(action);
            Guid compositeId = Guid.NewGuid();

            action.AddBinding(new InputBinding { path = composite, id = compositeId, isComposite = true });

            added.Add(new AddedBindingData
            {
                action = actionPath,
                id = compositeId.ToString(),
                path = composite,
                composite = true
            });

            foreach (string partName in partNames)
            {
                Guid partId = Guid.NewGuid();

                action.AddBinding(new InputBinding { path = string.Empty, name = partName, groups = groups, id = partId, isPartOfComposite = true });

                added.Add(new AddedBindingData
                {
                    action = actionPath,
                    id = partId.ToString(),
                    path = string.Empty,
                    groups = groups,
                    name = partName,
                    part = true
                });
            }

            return FindBindingIndex(action, compositeId.ToString());
        }


        public static bool ClearBinding(List<AddedBindingData> added, InputAction action, int bindingIndex)
        {
            if (action == null || bindingIndex < 0 || bindingIndex >= action.bindings.Count) return false;
            if (action.bindings[bindingIndex].isComposite) return false;

            if (action.bindings[bindingIndex].isPartOfComposite)
            {
                action.ApplyBindingOverride(bindingIndex, string.Empty);

                int composite = FindCompositeOf(action, bindingIndex);
                if (composite >= 0 && FindAddedBinding(added, action.bindings[composite].id.ToString()) >= 0 && ArePartsEmpty(action, composite)) RemoveComposite(added, action, composite);

                return true;
            }


            string id = action.bindings[bindingIndex].id.ToString();
            int addedIndex = FindAddedBinding(added, id);

            if (addedIndex >= 0)
            {
                EraseBinding(action, id);
                added.RemoveAt(addedIndex);
            }
            else action.ApplyBindingOverride(bindingIndex, string.Empty);

            return true;
        }

        public static bool IsAddedBinding(List<AddedBindingData> added, InputAction action, int bindingIndex)
        {
            if (action == null || bindingIndex < 0 || bindingIndex >= action.bindings.Count) return false;

            return FindAddedBinding(added, action.bindings[bindingIndex].id.ToString()) >= 0;
        }
        #endregion



        #region Added Bindings
        private static void SetAddedBindings(InputActionAsset asset, List<AddedBindingData> added, List<AddedBindingData> saved, string logPrefix)
        {
            for (int i = added.Count - 1; i >= 0; i--)
            {
                AddedBindingData current = added[i];
                if (saved != null && saved.Exists(other => other.id == current.id)) continue;

                EraseBinding(asset.FindAction(current.action), current.id);
                added.RemoveAt(i);
            }

            if (saved == null) return;


            foreach (AddedBindingData binding in saved)
            {
                if (FindAddedBinding(added, binding.id) >= 0) continue;

                InputAction action = asset.FindAction(binding.action);
                if (action == null || !Guid.TryParse(binding.id, out Guid id))
                {
                    if (logPrefix != null) Debug.LogWarning($"{logPrefix}: Couldn't restore added binding '{binding.id}' of '{binding.action}'.");

                    continue;
                }

                if (FindBindingIndex(action, binding.id) < 0)
                {
                    action.AddBinding(new InputBinding
                    {
                        path = binding.path ?? string.Empty,
                        groups = binding.groups,
                        name = binding.name,
                        id = id,
                        isComposite = binding.composite,
                        isPartOfComposite = binding.part
                    });
                }

                added.Add(binding);
            }
        }


        private static int FindAddedBinding(List<AddedBindingData> added, string id) => added.FindIndex(binding => binding.id == id);

        private static int FindBindingIndex(InputAction action, string id)
        {
            for (int i = 0; i < action.bindings.Count; i++)
                if (action.bindings[i].id.ToString() == id) return i;

            return -1;
        }

        private static void EraseBinding(InputAction action, string id)
        {
            if (action == null || FindBindingIndex(action, id) < 0) return;

            action.ChangeBindingWithId(id).Erase();
        }


        private static bool ArePartsEmpty(InputAction action, int composite)
        {
            for (int i = composite + 1; i < action.bindings.Count && action.bindings[i].isPartOfComposite; i++)
                if (!string.IsNullOrEmpty(action.bindings[i].effectivePath)) return false;

            return true;
        }

        private static void RemoveComposite(List<AddedBindingData> added, InputAction action, int composite)
        {
            for (int i = composite + 1; i < action.bindings.Count && action.bindings[i].isPartOfComposite; i++)
            {
                int partIndex = FindAddedBinding(added, action.bindings[i].id.ToString());
                if (partIndex >= 0) added.RemoveAt(partIndex);
            }

            string id = action.bindings[composite].id.ToString();
            int addedIndex = FindAddedBinding(added, id);
            if (addedIndex >= 0) added.RemoveAt(addedIndex);

            EraseBinding(action, id);
        }


        private static string GetActionPath(InputAction action) => action.actionMap != null ? $"{action.actionMap.name}/{action.name}" : action.name;

        public static string GetBindingGroup(InputActionAsset asset, string controlScheme)
        {
            if (string.IsNullOrEmpty(controlScheme) || asset == null) return controlScheme;

            InputControlScheme? scheme = asset.FindControlScheme(controlScheme);

            return scheme.HasValue ? scheme.Value.bindingGroup : controlScheme;
        }
        #endregion



        #region Conflicts
        public static string FindBindingConflict(InputAction action, string candidateControlPath, string bindingGroup)
        {
            if (action?.actionMap == null || string.IsNullOrEmpty(candidateControlPath)) return null;

            InputControl candidateControl = UnityEngine.InputSystem.InputSystem.FindControl(candidateControlPath);
            if (candidateControl == null) return null;


            foreach (var otherAction in action.actionMap.actions)
            {
                if (otherAction == action) continue;

                if (FindConflictingBinding(otherAction, candidateControl, bindingGroup) >= 0) return otherAction.name;
            }

            return null;
        }


        private static int FindConflictingBinding(InputAction action, InputControl control, string bindingGroup)
        {
            for (int i = 0; i < action.bindings.Count; i++)
            {
                var binding = action.bindings[i];

                if (binding.isComposite || binding.isPartOfComposite) continue;
                if (!string.IsNullOrEmpty(bindingGroup) && !string.IsNullOrEmpty(binding.groups) && !binding.groups.Contains(bindingGroup)) continue;

                string boundPath = binding.effectivePath;
                if (string.IsNullOrEmpty(boundPath)) continue;

                if (UnityEngine.InputSystem.InputSystem.FindControl(boundPath) == control) return i;
            }

            return -1;
        }


        private static void SwapConflict(InputAction action, string newPath, string previousPath, string bindingGroup)
        {
            string conflict = FindBindingConflict(action, newPath, bindingGroup);
            if (conflict == null) return;


            InputAction other = action.actionMap.FindAction(conflict);
            InputControl control = UnityEngine.InputSystem.InputSystem.FindControl(newPath);
            if (other == null || control == null) return;

            int index = FindConflictingBinding(other, control, bindingGroup);
            if (index >= 0) other.ApplyBindingOverride(index, previousPath ?? string.Empty);
        }


        private static int FindDuplicateBinding(InputAction action, int bindingIndex, InputControl control, string bindingGroup)
        {
            if (action == null || control == null || bindingIndex < 0 || bindingIndex >= action.bindings.Count) return -1;

            var rebound = action.bindings[bindingIndex];
            int composite = rebound.isPartOfComposite ? FindCompositeOf(action, bindingIndex) : -1;

            for (int i = 0; i < action.bindings.Count; i++)
            {
                if (i == bindingIndex) continue;

                var binding = action.bindings[i];

                if (binding.isComposite || binding.isPartOfComposite != rebound.isPartOfComposite) continue;
                if (rebound.isPartOfComposite && FindCompositeOf(action, i) != composite) continue;
                if (!string.IsNullOrEmpty(bindingGroup) && !string.IsNullOrEmpty(binding.groups) && !binding.groups.Contains(bindingGroup)) continue;

                string boundPath = binding.effectivePath;
                if (string.IsNullOrEmpty(boundPath)) continue;

                if (UnityEngine.InputSystem.InputSystem.FindControl(boundPath) == control) return i;
            }

            return -1;
        }

        private static int FindCompositeOf(InputAction action, int partIndex)
        {
            for (int i = partIndex; i >= 0; i--)
                if (action.bindings[i].isComposite) return i;

            return -1;
        }


        private static bool SwapDuplicate(InputAction action, int bindingIndex, string newPath, string previousPath, string bindingGroup)
        {
            InputControl control = UnityEngine.InputSystem.InputSystem.FindControl(newPath);

            int index = FindDuplicateBinding(action, bindingIndex, control, bindingGroup);
            if (index < 0) return false;

            action.ApplyBindingOverride(index, previousPath ?? string.Empty);

            return true;
        }
        #endregion



        #region Interactive Rebinding
        public static InputActionRebindingExtensions.RebindingOperation StartInteractiveRebind(InputActionAsset asset, List<AddedBindingData> added, InputAction action, int bindingIndex, RebindSettings settings, Action onChanged, Action onComplete, Action onCancel, string logPrefix)
        {
            if (action == null) return null;

            if (bindingIndex >= action.bindings.Count || (bindingIndex >= 0 && action.bindings[bindingIndex].isComposite))
            {
                if (logPrefix != null) Debug.LogWarning($"{logPrefix}: Can't rebind binding {bindingIndex} of '{action.name}'.");

                return null;
            }


            settings ??= new RebindSettings();

            string bindingGroup = GetBindingGroup(asset, settings.schemeFilter);
            string previousPath = bindingIndex >= 0 ? action.bindings[bindingIndex].effectivePath : null;
            bool isCompositePart = bindingIndex >= 0 && action.bindings[bindingIndex].isPartOfComposite;

            bool wasEnabled = action.enabled;
            bool clearRequested = false;

            action.Disable();

            var rebind = action.PerformInteractiveRebinding(bindingIndex);


            if (!string.IsNullOrEmpty(settings.schemeFilter) && asset != null)
            {
                InputControlScheme? scheme = asset.FindControlScheme(settings.schemeFilter);

                if (scheme.HasValue)
                {
                    foreach (var deviceRequirement in scheme.Value.deviceRequirements)
                        rebind.WithControlsHavingToMatchPath(deviceRequirement.controlPath);
                }
            }


            if (settings.cancelPath != null) rebind.WithCancelingThrough(settings.cancelPath);
            else if (!string.IsNullOrEmpty(settings.clearPath)) rebind.WithCancelingThrough(string.Empty);


            rebind.OnPotentialMatch(op =>
            {
                var candidate = isCompositePart ? PreferDirection(op) : op.selectedControl;
                if (candidate == null) return;

                if (settings.IsClearControl(candidate))
                {
                    op.Complete();
                    return;
                }

                if (FindDuplicateBinding(action, bindingIndex, candidate, bindingGroup) >= 0)
                {
                    settings.onConflict?.Invoke(action.name);

                    if (settings.conflictMode != RebindConflictMode.Swap)
                    {
                        op.RemoveCandidate(candidate);
                        return;
                    }
                }
                else
                {
                    string conflictingAction = FindBindingConflict(action, candidate.path, bindingGroup);

                    if (conflictingAction != null)
                    {
                        settings.onConflict?.Invoke(conflictingAction);

                        if (settings.conflictMode == RebindConflictMode.Block)
                        {
                            op.RemoveCandidate(candidate);
                            return;
                        }
                    }
                }

                op.Complete();
            });


            if (bindingIndex >= 0)
            {
                rebind.OnApplyBinding((op, path) =>
                {
                    if (settings.IsClearControl(op.selectedControl))
                    {
                        clearRequested = true;
                        return;
                    }

                    action.ApplyBindingOverride(bindingIndex, path);

                    if (settings.conflictMode == RebindConflictMode.Swap && !SwapDuplicate(action, bindingIndex, path, previousPath, bindingGroup)) SwapConflict(action, path, previousPath, bindingGroup);
                });
            }


            rebind.OnComplete(op =>
                {
                    op.Dispose();

                    if (clearRequested) ClearBinding(added, action, bindingIndex);

                    if (wasEnabled) action.Enable();

                    onChanged?.Invoke();
                    onComplete?.Invoke();
                })
                .OnCancel(op =>
                {
                    op.Dispose();

                    if (wasEnabled) action.Enable();

                    onCancel?.Invoke();
                })
                .Start();

            return rebind;
        }


        private static InputControl PreferDirection(InputActionRebindingExtensions.RebindingOperation op)
        {
            var candidate = op.selectedControl;
            if (candidate == null || candidate.synthetic || candidate.parent is not Vector2Control parent) return candidate;

            bool hasDirection = false;

            foreach (var other in op.candidates)
            {
                if (other != candidate && other.synthetic && other.parent == parent)
                {
                    hasDirection = true;
                    break;
                }
            }

            if (!hasDirection) return candidate;

            op.RemoveCandidate(candidate);

            return op.selectedControl;
        }
        #endregion
    }
    #endregion




    #region BufferedInputs
    public class BufferedInput
    {
        #region Variables
        public readonly float bufferDuration;
        public readonly bool ignoreTimeScale;

        public float remainingTime;


        public bool isActive => remainingTime > 0f;
        #endregion



        #region Main
        public BufferedInput(float bufferDuration, bool ignoreTimeScale)
        {
            this.bufferDuration = bufferDuration;
            this.ignoreTimeScale = ignoreTimeScale;
            remainingTime = 0f;
        }
        #endregion

        
        #region Logic
        public void ResetBuffer() => remainingTime = bufferDuration;

        public void Consume() => remainingTime = 0f;
        #endregion
    }
    #endregion




    #region ActionHooks
    public class ActionHooks
    {
        #region Variables
        public readonly InputAction action;

        public BufferedInput downBuffer;
        public BufferedInput upBuffer;

        public readonly List<Action> downListeners = new();
        public readonly List<Action> upListeners = new();

        private bool subscribed;


        public bool hasAnyHooks => downBuffer != null || upBuffer != null || downListeners.Count > 0 || upListeners.Count > 0;
        #endregion



        #region Main
        public ActionHooks(InputAction action) => this.action = action;
        
        public void Tick()
        {
            if (downBuffer != null && downBuffer.remainingTime > 0f)
            {
                float delta = downBuffer.ignoreTimeScale ? Time.unscaledDeltaTime : Time.deltaTime;
                downBuffer.remainingTime -= delta;
            }

            if (upBuffer != null && upBuffer.remainingTime > 0f)
            {
                float delta = upBuffer.ignoreTimeScale ? Time.unscaledDeltaTime : Time.deltaTime;
                upBuffer.remainingTime -= delta;
            }
        }
        #endregion


        #region Logic
        public void EnsureSubscribed()
        {
            if (subscribed) return;
            subscribed = true;

            action.performed += OnPerformed;
            action.canceled += OnCanceled;
        }
        public void Unsubscribe()
        {
            if (!subscribed) return;
            subscribed = false;

            action.performed -= OnPerformed;
            action.canceled -= OnCanceled;
        }

        private void OnPerformed(InputAction.CallbackContext ctx)
        {
            downBuffer?.ResetBuffer();

            foreach (var listener in downListeners)
                listener?.Invoke();
        }
        private void OnCanceled(InputAction.CallbackContext ctx)
        {
            upBuffer?.ResetBuffer();

            foreach (var listener in upListeners)
                listener?.Invoke();
        }
        #endregion
    }
    #endregion
}
