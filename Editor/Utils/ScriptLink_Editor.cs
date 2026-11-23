#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

using static SETB.HandyEditorFunctions;

namespace SHUU._Editor.Utils
{
    internal static class ScriptLinkMenu
    {
        #region Variables
        private const string Path = "Tools/Sprout's Handy Unity Utils/Script Link/Unlock Components On Selection";
        #endregion




        #region Main
        [MenuItem(Path)]
        private static void UnlockSelection()
        {
            foreach (GameObject obj in Selection.gameObjects)
            {
                foreach (Component component in obj.GetComponents<Component>())
                {
                    if (component == null || (component.hideFlags & HideFlags.NotEditable) == 0) continue;

                    Record(component, "Unlock Component");

                    component.hideFlags &= ~HideFlags.NotEditable;

                    UtilitySetDirty(component);
                }
            }
        }


        [MenuItem(Path, true)]
        private static bool UnlockSelectionValidate() => Selection.gameObjects.Length > 0;
        #endregion
    }
}
#endif
