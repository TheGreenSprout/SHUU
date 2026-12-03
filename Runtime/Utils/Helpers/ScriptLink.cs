using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using UnityEngine;

using Alchemy.Inspector;

#if UNITY_EDITOR
using UnityEditor;
#endif

using Object = UnityEngine.Object;

namespace SHUU.Utils.Helpers
{
    [ExecuteAlways]
    [DefaultExecutionOrder(-10000)]
    public class ScriptLink : MonoBehaviour
    {
        #region Enums
        public enum LinkMode
        {
            CopyValues,
            ShareInstance
        }

        public enum CopyTiming
        {
            OnAwake,
            Live,
            Manual
        }
        #endregion




        #region Variables
        [Tooltip("The script this object links to. Its inspector shows underneath: editing it there edits the source, so every linked object follows.")]
        [Required("Pick the script this object links to.")]
        [ValidateInput(nameof(SourceRunsInScene), "Share Instance needs a source in a scene: a prefab asset never runs.")]
        [ComponentPicker(typeof(ScriptLink)), InlineInspector("Source Values")]
        [SerializeField] private MonoBehaviour source;

        [Tooltip("Copy Values: this object gets its own copy of the script with the same inspector values.\nShare Instance: this object uses the source instance itself, private state included. The script still only runs on the source's object (its Update, transform and collisions are the source's).")]
        [ValidateInput(nameof(HasNoLeftoverCopy), "This object still has a copy it no longer uses (from Copy Values mode, or made for an earlier source). It runs on its own, and GetComponentOrLinked<T>() can find it before the linked script. Remove it with Remove Leftover Copy.")]
        [SerializeField] private LinkMode mode = LinkMode.CopyValues;


        [Tooltip("When values get copied in play mode (in edit mode they're always kept in sync).\nOn Awake: once, at start.\nLive: every time the source's values change.\nManual: only when CopyNow() is called.")]
        [ShowIf(nameof(IsCopyMode))]
        [SerializeField] private CopyTiming runtimeCopy = CopyTiming.OnAwake;

        [Tooltip("Seconds between checks for changes in Live mode (unscaled time). 0 = every frame.\nEach check turns the whole source into JSON, so a small delay saves a lot with big scripts or many links.")]
        [ShowIf(nameof(IsLiveMode)), Min(0f)]
        [SerializeField] private float liveCheckInterval = 0f;

        [Tooltip("References to the source's own object or its children (its Rigidbody, a child Transform...) get pointed at the matching ones on this object instead.")]
        [ShowIf(nameof(IsCopyMode))]
        [SerializeField] private bool remapLocalReferences = true;

        [Tooltip("Greys out the local copy in the inspector, since its values get overwritten anyway.")]
        [ShowIf(nameof(IsCopyMode))]
        [SerializeField] private bool lockLocalCopy = true;

        [Tooltip("The copy on this object that receives the source's values. Added automatically.")]
        [ShowIf(nameof(IsCopyMode)), ReadOnly]
        [SerializeField] private MonoBehaviour localCopy;

        [SerializeField, HideInInspector] private List<MonoBehaviour> leftoverCopies = new List<MonoBehaviour>();



        public MonoBehaviour Source => source;
        public LinkMode Mode => mode;
        public MonoBehaviour LocalCopy => localCopy;

        public MonoBehaviour Target => mode == LinkMode.ShareInstance ? source : localCopy;



        // Internal
        private string lastSourceJson;
        [NonSerialized] private float nextLiveCheck;
#if UNITY_EDITOR
        private string lastCopyJson;
        [NonSerialized] private int pendingCopyUndoGroup = -1;
        [NonSerialized] private MonoBehaviour lockedCopy;

        [NonSerialized] private int lastSourceDirtyCount = -1;
        [NonSerialized] private int lastCopyDirtyCount = -1;
#endif
        private bool warnedMissingMatch;


        private static readonly List<ScriptLink> LinkBuffer = new List<ScriptLink>();
        private static readonly List<Component> ComponentBuffer = new List<Component>();
        private static readonly List<Transform> PathBuffer = new List<Transform>();
        private static readonly List<MonoBehaviour> RemovalBuffer = new List<MonoBehaviour>();
        #endregion




        #region Main
        private void Awake()
        {
            if (!Application.isPlaying || !enabled || mode != LinkMode.CopyValues || !HasValidSource) return;

            EnsureLocalCopy();

            if (runtimeCopy != CopyTiming.Manual) CopyNow();
        }


        private void OnEnable()
        {
#if UNITY_EDITOR
            EditorLinks.Add(this);
            MarkForResync();
#endif
            RefreshLock();
        }

        private void OnDisable()
        {
#if UNITY_EDITOR
            EditorLinks.Remove(this);
#endif
            RefreshLock();
        }

#if UNITY_EDITOR
        private void OnDestroy()
        {
            if (lockedCopy != null) ReleaseLock(lockedCopy);

            lockedCopy = null;
        }
#endif


#if UNITY_EDITOR
        private void OnValidate()
        {
            Sanitize();

            if (NeedsLocalCopy && !Application.isPlaying)
            {
                if (pendingCopyUndoGroup < 0) pendingCopyUndoGroup = Undo.GetCurrentGroup();

                EditorApplication.delayCall -= CreateMissingCopy;
                EditorApplication.delayCall += CreateMissingCopy;
            }
        }
#endif


        private void Update()
        {
            if (!Application.isPlaying || mode != LinkMode.CopyValues || runtimeCopy != CopyTiming.Live) return;
            if (!HasValidSource || localCopy == null) return;

            if (liveCheckInterval > 0f)
            {
                if (Time.unscaledTime < nextLiveCheck) return;

                nextLiveCheck = Time.unscaledTime + liveCheckInterval;
            }

            string sourceJson = JsonUtility.ToJson(source);

            if (sourceJson != lastSourceJson) WriteCopy(sourceJson);
        }
        #endregion



        #region Public API
        public void Link(MonoBehaviour newSource, LinkMode newMode)
        {
            source = newSource;
            mode = newMode;

            Sanitize();

            if (mode == LinkMode.CopyValues) CopyNow();
        }

        public MonoBehaviour EnsureLocalCopy()
        {
            if (mode != LinkMode.CopyValues || !HasValidSource) return null;

            if (localCopy == null) localCopy = FindExistingCopy();

            if (localCopy == null)
            {
                localCopy = AddCopyComponent(source.GetType());
                lastSourceJson = null;

                if (localCopy == null) Debug.LogWarning($"[SHUU] ScriptLink on '{name}' couldn't add a {source.GetType().Name} to this object.", this);
            }

            RefreshLock();

            return localCopy;
        }

        [Button, LabelText("Copy Now"), ShowIf(nameof(CanCopyNow))]
        public void CopyNow()
        {
            if (mode != LinkMode.CopyValues || !HasValidSource) return;
            if (localCopy == null && EnsureLocalCopy() == null) return;

            WriteCopy(JsonUtility.ToJson(source));
        }


        [Button, LabelText("Remove Leftover Copy"), ShowIf(nameof(HasLeftoverCopy))]
        public void RemoveLeftoverCopies()
        {
            RemovalBuffer.Clear();

            if (mode == LinkMode.ShareInstance && localCopy != null) RemovalBuffer.Add(localCopy);

            foreach (MonoBehaviour copy in leftoverCopies)
                if (copy != null && !RemovalBuffer.Contains(copy)) RemovalBuffer.Add(copy);

            if (RemovalBuffer.Count == 0) return;


#if UNITY_EDITOR
            bool undoable = !Application.isPlaying;
            int group = -1;

            if (undoable)
            {
                Undo.SetCurrentGroupName("Remove Leftover Copy");
                group = Undo.GetCurrentGroup();

                Undo.RecordObject(this, "Remove Leftover Copy");
            }
#endif

            if (mode == LinkMode.ShareInstance) localCopy = null;
            leftoverCopies.Clear();

            RefreshLock();

            foreach (MonoBehaviour copy in RemovalBuffer)
            {
#if UNITY_EDITOR
                if (undoable)
                {
                    Undo.DestroyObjectImmediate(copy);
                    continue;
                }
#endif
                Destroy(copy);
            }

            RemovalBuffer.Clear();

#if UNITY_EDITOR
            if (undoable) Undo.CollapseUndoOperations(group);
#endif
        }


        public static bool TryGetLinked<T>(GameObject obj, out T result) where T : class
        {
            if (obj.TryGetComponent(out result)) return true;

            obj.GetComponents(LinkBuffer);

            foreach (ScriptLink link in LinkBuffer)
            {
                if (!link.enabled) continue;

                MonoBehaviour target = link.Target;

                if (target != null && target is T match)
                {
                    result = match;

                    return true;
                }
            }

            result = null;

            return false;
        }
        #endregion



        #region Logic

        #region Properties
        private bool HasValidSource => source != null && !(source is ScriptLink);
        #endregion


        private void Sanitize()
        {
#if UNITY_EDITOR
            MonoBehaviour previousCopy = localCopy;
#endif

            if (source is ScriptLink otherLink) source = FirstLinkableScript(otherLink.gameObject);

            if (source != null && source == localCopy)
            {
                Debug.LogWarning($"[SHUU] ScriptLink on '{name}' can't use its own local copy as the source.", this);

                source = null;
            }

            leftoverCopies ??= new List<MonoBehaviour>();

            if (localCopy != null && (source == null || localCopy.GetType() != source.GetType()))
            {
                if (!leftoverCopies.Contains(localCopy)) leftoverCopies.Add(localCopy);

                localCopy = null;
            }

            if (mode == LinkMode.CopyValues && localCopy == null) localCopy = FindExistingCopy();

            for (int i = leftoverCopies.Count - 1; i >= 0; i--)
                if (leftoverCopies[i] == null || leftoverCopies[i] == localCopy) leftoverCopies.RemoveAt(i);

            lastSourceJson = null;
#if UNITY_EDITOR
            lastCopyJson = null;
            lastSourceDirtyCount = -1;

            if (previousCopy != null && previousCopy != localCopy) ReleaseLock(previousCopy);
#endif
            warnedMissingMatch = false;

            RefreshLock();
        }

        private static MonoBehaviour FirstLinkableScript(GameObject obj)
        {
            foreach (MonoBehaviour script in obj.GetComponents<MonoBehaviour>())
                if (script != null && !(script is ScriptLink)) return script;

            return null;
        }


        private MonoBehaviour FindExistingCopy()
        {
            if (!HasValidSource) return null;

            Type type = source.GetType();

            GetComponents(LinkBuffer);

            foreach (Component candidate in GetComponents(type))
            {
                if (candidate == null || candidate == source || candidate.GetType() != type || IsClaimedByOtherLink(candidate)) continue;

                return (MonoBehaviour)candidate;
            }

            return null;
        }

        private bool IsClaimedByOtherLink(Component candidate)
        {
            foreach (ScriptLink link in LinkBuffer)
                if (link != this && (link.localCopy == candidate || link.leftoverCopies.Contains((MonoBehaviour)candidate))) return true;

            return false;
        }

        private MonoBehaviour AddCopyComponent(Type type)
        {
#if UNITY_EDITOR
            if (!Application.isPlaying)
            {
                Undo.RecordObject(this, "Create Linked Copy");

                return Undo.AddComponent(gameObject, type) as MonoBehaviour;
            }
#endif
            return gameObject.AddComponent(type) as MonoBehaviour;
        }


        private void WriteCopy(string sourceJson)
        {
#if UNITY_EDITOR
            string before = Application.isPlaying ? null : JsonUtility.ToJson(localCopy);
#endif
            JsonUtility.FromJsonOverwrite(sourceJson, localCopy);

            if (remapLocalReferences) Remapper.Run(localCopy, FindMatch);

            lastSourceJson = sourceJson;

#if UNITY_EDITOR
            if (Application.isPlaying) return;

            lastCopyJson = JsonUtility.ToJson(localCopy);

            if (lastCopyJson != before)
            {
                EditorUtility.SetDirty(localCopy);
                PrefabUtility.RecordPrefabInstancePropertyModifications(localCopy);
            }

            lastSourceDirtyCount = EditorUtility.GetDirtyCount(source);
            lastCopyDirtyCount = EditorUtility.GetDirtyCount(localCopy);
#endif
        }


        private MonoBehaviour CopyToLock => enabled && lockLocalCopy && mode == LinkMode.CopyValues ? localCopy : null;

        private void RefreshLock()
        {
#if UNITY_EDITOR
            MonoBehaviour wanted = CopyToLock;

            if (lockedCopy != null && lockedCopy != wanted) ReleaseLock(lockedCopy);
            if (wanted == null && localCopy != null) ReleaseLock(localCopy);

            lockedCopy = wanted;

            if (wanted == null) return;

            LockOwners[wanted] = this;
            SetLocked(wanted, true);
#endif
        }



        #region Reference Remapping
        private Object FindMatch(Object original)
        {
            if (original == null) return original;
            if (original == source) return localCopy;

            GameObject owner = original is GameObject go ? go : original is Component component ? component.gameObject : null;

            if (owner == null) return original;

            Transform sourceRoot = source.transform;

            if (!owner.transform.IsChildOf(sourceRoot)) return original;


            Transform matchTransform = MatchTransform(sourceRoot, owner.transform, transform);

            if (matchTransform == null) return KeepWithWarning(original);

            if (original is GameObject) return matchTransform.gameObject;


            Type type = original.GetType();
            int index = IndexAmongType(owner, (Component)original, type, source);
            Component match = NthComponentOfType(matchTransform.gameObject, type, index, localCopy);

            return match != null ? match : KeepWithWarning(original);
        }

        private Object KeepWithWarning(Object original)
        {
            if (!warnedMissingMatch)
            {
                warnedMissingMatch = true;

                Debug.LogWarning($"[SHUU] ScriptLink on '{name}': there's no '{original.name}' ({original.GetType().Name}) in the same spot under this object, so the copy still points at the source's one.", this);
            }

            return original;
        }


        private static Transform MatchTransform(Transform sourceRoot, Transform target, Transform matchRoot)
        {
            PathBuffer.Clear();

            for (Transform t = target; t != sourceRoot; t = t.parent) PathBuffer.Add(t);

            Transform current = matchRoot;

            for (int i = PathBuffer.Count - 1; i >= 0 && current != null; i--)
                current = NthChildNamed(current, PathBuffer[i].name, SameNameIndex(PathBuffer[i]));

            return current;
        }

        private static int SameNameIndex(Transform t)
        {
            Transform parent = t.parent;
            int siblingIndex = t.GetSiblingIndex();
            int index = 0;

            for (int i = 0; i < siblingIndex; i++)
                if (parent.GetChild(i).name == t.name) index++;

            return index;
        }

        private static Transform NthChildNamed(Transform parent, string childName, int n)
        {
            for (int i = 0; i < parent.childCount; i++)
            {
                Transform child = parent.GetChild(i);

                if (child.name == childName && n-- == 0) return child;
            }

            return null;
        }


        private static int IndexAmongType(GameObject owner, Component target, Type type, Object skip)
        {
            owner.GetComponents(type, ComponentBuffer);

            int index = 0;

            foreach (Component c in ComponentBuffer)
            {
                if (c == null || c == skip || c.GetType() != type) continue;
                if (c == target) return index;

                index++;
            }

            return -1;
        }

        private static Component NthComponentOfType(GameObject owner, Type type, int n, Object skip)
        {
            if (n < 0) return null;

            owner.GetComponents(type, ComponentBuffer);

            foreach (Component c in ComponentBuffer)
            {
                if (c == null || c == skip || c.GetType() != type) continue;
                if (n-- == 0) return c;
            }

            return null;
        }


        private static class Remapper
        {
            private const int MaxDepth = 10;

            private readonly struct RemapField
            {
                public readonly FieldInfo info;
                public readonly bool byReference;


                public RemapField(FieldInfo info, bool byReference)
                {
                    this.info = info;
                    this.byReference = byReference;
                }
            }


            private static readonly Dictionary<Type, RemapField[]> FieldCache = new Dictionary<Type, RemapField[]>();
            private static readonly Dictionary<Type, bool> MayHoldCache = new Dictionary<Type, bool>();
            private static readonly HashSet<object> Visited = new HashSet<object>(ReferenceComparer.Instance);

            private static Func<Object, Object> map;


            public static void Run(object root, Func<Object, Object> mapper)
            {
                map = mapper;

                Visited.Clear();
                Visited.Add(root);

                RemapFields(root, 0);

                Visited.Clear();
                map = null;
            }


            private static void RemapFields(object owner, int depth)
            {
                foreach (RemapField field in FieldsThatMayHoldReferences(owner.GetType()))
                {
                    object value = field.info.GetValue(owner);
                    object remapped = RemapValue(value, depth, field.byReference);

                    if (!ReferenceEquals(value, remapped) || field.info.FieldType.IsValueType) field.info.SetValue(owner, remapped);
                }
            }

            private static object RemapValue(object value, int depth, bool byReference)
            {
                if (value == null) return null;
                if (value is Object unityObject) return map(unityObject);
                if (depth >= MaxDepth) return value;

                Type type = value.GetType();

                if (!type.IsValueType && !Visited.Add(value)) return value;

                if (value is IList list && ElementTypeOf(type) is Type elementType)
                {
                    if (!byReference && !MayHoldReferences(elementType)) return value;

                    for (int i = 0; i < list.Count; i++)
                    {
                        object element = list[i];
                        object remapped = RemapValue(element, depth + 1, byReference);

                        if (!ReferenceEquals(element, remapped) || (element != null && element.GetType().IsValueType)) list[i] = remapped;
                    }

                    return value;
                }

                RemapFields(value, depth + 1);

                return value;
            }


            private static Type ElementTypeOf(Type type)
            {
                if (type.IsArray) return type.GetArrayRank() == 1 ? type.GetElementType() : null;
                if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(List<>)) return type.GetGenericArguments()[0];

                return null;
            }

            private static bool MayHoldReferences(Type type)
            {
                if (MayHoldCache.TryGetValue(type, out bool cached)) return cached;

                MayHoldCache[type] = true;

                bool result;

                if (typeof(Object).IsAssignableFrom(type)) result = true;
                else if (ElementTypeOf(type) is Type elementType) result = ElementTypeOf(elementType) == null && MayHoldReferences(elementType);
                else result = IsSerializedInline(type) && FieldsThatMayHoldReferences(type).Length > 0;

                MayHoldCache[type] = result;

                return result;
            }

            private static bool IsSerializedInline(Type type)
            {
                if (type.IsPrimitive || type.IsEnum || type == typeof(string) || type == typeof(decimal)) return false;
                if (type.IsInterface || type.IsAbstract || type == typeof(object)) return false;
                if (!type.IsSerializable) return false;
                if (type.Namespace != null && (type.Namespace == "System" || type.Namespace.StartsWith("System."))) return false;

                return true;
            }

            private static RemapField[] FieldsThatMayHoldReferences(Type type)
            {
                if (FieldCache.TryGetValue(type, out RemapField[] cached)) return cached;

                var fields = new List<RemapField>();

                for (Type t = type; t != null && t != typeof(MonoBehaviour) && t != typeof(object); t = t.BaseType)
                {
                    foreach (FieldInfo field in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                    {
                        if (field.IsInitOnly || field.IsNotSerialized) continue;

                        bool byReference = field.IsDefined(typeof(SerializeReference), true);

                        if (!field.IsPublic && !byReference && !field.IsDefined(typeof(SerializeField), true)) continue;

                        if (byReference || MayHoldReferences(field.FieldType)) fields.Add(new RemapField(field, byReference));
                    }
                }

                RemapField[] result = fields.ToArray();

                FieldCache[type] = result;

                return result;
            }


            private sealed class ReferenceComparer : IEqualityComparer<object>
            {
                public static readonly ReferenceComparer Instance = new ReferenceComparer();

                bool IEqualityComparer<object>.Equals(object x, object y) => ReferenceEquals(x, y);
                int IEqualityComparer<object>.GetHashCode(object obj) => RuntimeHelpers.GetHashCode(obj);
            }
        }
        #endregion
        


        #region Editor

        #region Inspector
        private bool IsCopyMode => mode == LinkMode.CopyValues;
        private bool NeedsLocalCopy => IsCopyMode && HasValidSource && localCopy == null;
        private bool IsLiveMode => IsCopyMode && runtimeCopy == CopyTiming.Live;
        private bool HasLeftoverCopy => (mode == LinkMode.ShareInstance && localCopy != null) || HasOldSourceCopies;

        private bool HasOldSourceCopies
        {
            get
            {
                if (leftoverCopies == null) return false;

                foreach (MonoBehaviour copy in leftoverCopies)
                    if (copy != null) return true;

                return false;
            }
        }
        private bool CanCopyNow => Application.isPlaying && IsCopyMode;

        private bool HasNoLeftoverCopy(object _) => !HasLeftoverCopy;

        private bool SourceRunsInScene(object _)
        {
#if UNITY_EDITOR
            return mode != LinkMode.ShareInstance || source == null || !EditorUtility.IsPersistent(source);
#else
            return true;
#endif
        }


#if UNITY_EDITOR
        private void CreateMissingCopy()
        {
            int undoGroup = pendingCopyUndoGroup;
            pendingCopyUndoGroup = -1;

            if (this == null || Application.isPlaying || EditorUtility.IsPersistent(this) || !gameObject.scene.IsValid()) return;
            if (!NeedsLocalCopy) return;

            EnsureLocalCopy();
            CopyNow();

            if (undoGroup >= 0) Undo.CollapseUndoOperations(undoGroup);
        }
#endif
        #endregion



        #region Editor Sync
#if UNITY_EDITOR
        private const double EditorSyncInterval = 0.2;

        private static readonly HashSet<ScriptLink> EditorLinks = new HashSet<ScriptLink>();
        private static readonly List<ScriptLink> EditorSyncBuffer = new List<ScriptLink>();

        private static readonly Dictionary<MonoBehaviour, ScriptLink> LockOwners = new Dictionary<MonoBehaviour, ScriptLink>();
        private static readonly List<MonoBehaviour> OrphanedLocks = new List<MonoBehaviour>();

        private static double nextEditorSync;
        private static bool inspectorRebuildQueued;


        [InitializeOnLoadMethod]
        private static void HookEditorSync()
        {
            EditorApplication.update += EditorSyncTick;
            EditorApplication.hierarchyChanged += ForceRemapResync;
            EditorApplication.hierarchyChanged += ReleaseOrphanedLocks;
            EditorApplication.projectChanged += ForceAssetSourceResync;
            Undo.undoRedoPerformed += ForceEditorResync;
        }

        private static void EditorSyncTick()
        {
            if ((EditorLinks.Count == 0 && LockOwners.Count == 0) || EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (EditorApplication.timeSinceStartup < nextEditorSync) return;

            nextEditorSync = EditorApplication.timeSinceStartup + EditorSyncInterval;

            ReleaseOrphanedLocks();

            EditorLinks.RemoveWhere(link => link == null);

            EditorSyncBuffer.Clear();
            EditorSyncBuffer.AddRange(EditorLinks);

            foreach (ScriptLink link in EditorSyncBuffer) link.EditorSync();
        }

        private static void ForceEditorResync()
        {
            foreach (ScriptLink link in EditorLinks)
                if (link != null) link.MarkForResync();
        }

        private static void ForceRemapResync()
        {
            foreach (ScriptLink link in EditorLinks)
                if (link != null && link.remapLocalReferences) link.MarkForResync();
        }

        private static void ForceAssetSourceResync()
        {
            foreach (ScriptLink link in EditorLinks)
                if (link != null && link.source != null && EditorUtility.IsPersistent(link.source)) link.MarkForResync();
        }

        private void MarkForResync()
        {
            lastSourceJson = null;
            lastSourceDirtyCount = -1;
        }


        private void EditorSync()
        {
            RefreshLock();

            if (mode != LinkMode.CopyValues || !HasValidSource || localCopy == null) return;

            int sourceDirtyCount = EditorUtility.GetDirtyCount(source);
            int copyDirtyCount = EditorUtility.GetDirtyCount(localCopy);

            if (sourceDirtyCount == lastSourceDirtyCount && copyDirtyCount == lastCopyDirtyCount) return;

            string sourceJson = JsonUtility.ToJson(source);

            if (sourceJson == lastSourceJson && JsonUtility.ToJson(localCopy) == lastCopyJson)
            {
                lastSourceDirtyCount = sourceDirtyCount;
                lastCopyDirtyCount = copyDirtyCount;

                return;
            }

            WriteCopy(sourceJson);
        }


        private void ReleaseLock(MonoBehaviour copy)
        {
            if (LockOwners.TryGetValue(copy, out ScriptLink owner) && owner != null && owner != this && owner.lockedCopy == copy) return;

            LockOwners.Remove(copy);

            if (copy != null) SetLocked(copy, false);
        }

        private static void ReleaseOrphanedLocks()
        {
            OrphanedLocks.Clear();

            foreach (KeyValuePair<MonoBehaviour, ScriptLink> pair in LockOwners)
                if (pair.Key == null || pair.Value == null || pair.Value.lockedCopy != pair.Key) OrphanedLocks.Add(pair.Key);

            foreach (MonoBehaviour copy in OrphanedLocks)
            {
                LockOwners.Remove(copy);

                if (copy != null) SetLocked(copy, false);
            }

            OrphanedLocks.Clear();
        }

        private static void SetLocked(MonoBehaviour copy, bool locked)
        {
            HideFlags flags = locked ? copy.hideFlags | HideFlags.NotEditable : copy.hideFlags & ~HideFlags.NotEditable;

            if (copy.hideFlags == flags) return;

            copy.hideFlags = flags;

            if (inspectorRebuildQueued) return;

            inspectorRebuildQueued = true;
            EditorApplication.delayCall += RebuildInspector;
        }

        private static void RebuildInspector()
        {
            inspectorRebuildQueued = false;

            ActiveEditorTracker.sharedTracker.ForceRebuild();
        }
#endif
        #endregion

        #endregion
        
        #endregion
    }




    #region Helper class
    public static class ScriptLinkExtensions
    {
        public static T GetComponentOrLinked<T>(this GameObject obj) where T : class
            => ScriptLink.TryGetLinked(obj, out T result) ? result : null;

        public static T GetComponentOrLinked<T>(this Component component) where T : class
            => component.gameObject.GetComponentOrLinked<T>();


        public static bool TryGetComponentOrLinked<T>(this GameObject obj, out T result) where T : class
            => ScriptLink.TryGetLinked(obj, out result);

        public static bool TryGetComponentOrLinked<T>(this Component component, out T result) where T : class
            => ScriptLink.TryGetLinked(component.gameObject, out result);
    }
    #endregion
}
