#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

using SHUU.Utils.Helpers;

using SETB.SuperClasses;

namespace SHUU._Editor
{
    [CustomPropertyDrawer(typeof(ComponentPickerAttribute))]
    public class ComponentPicker_Drawer : PropertyDrawer_Base<ComponentPicker_Drawer>
    {
        #region Main
        protected override void Build(SerializedProperty property)
        {
            Type type = ComponentType();

            if (property.propertyType != SerializedPropertyType.ObjectReference || type == null)
            {
                DrawHelpBox($"[ComponentPicker] only works on component fields ({property.displayName}).", MessageType.Warning);

                return;
            }


            DrawObjectField(property, type);


            if (property.hasMultipleDifferentValues || !(property.objectReferenceValue is Component current)) return;

            Component[] candidates = Candidates(current, type);

            if (candidates.Length < 2) return;


            int index = Array.IndexOf(candidates, current);

            IterateIndent(1);
            int picked = DrawPopup(typeof(MonoBehaviour).IsAssignableFrom(type) ? "Script" : "Component", index, BuildLabels(candidates), out bool changed);
            IterateIndent(-1);

            if (changed && picked >= 0) RecordAndApply(property, () => property.objectReferenceValue = candidates[picked], "Pick Component");
        }
        #endregion



        #region Logic
        private void DrawObjectField(SerializedProperty property, Type type)
        {
            Rect rect = ReserveSpace(singleLineHeight);

            if (isLayout) return;

            ChangeCheck(() => EditorGUI.ObjectField(rect, property, type, new GUIContent(property.displayName, property.tooltip)));
        }


       private Type ComponentType()
        {
            Type type = fieldInfo.FieldType;

            if (type.IsArray) type = type.GetElementType();
            else if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(List<>)) type = type.GetGenericArguments()[0];

            return typeof(Component).IsAssignableFrom(type) ? type : null;
        }

        private Component[] Candidates(Component current, Type type) => current.GetComponents(type).Where(IsPickable).ToArray();

        private bool IsPickable(Component component)
        {
            if (component == null) return false;

            Type type = component.GetType();

            foreach (Type excluded in ((ComponentPickerAttribute)attribute).Exclude)
            {
                if (excluded.IsAssignableFrom(type)) return false;
            }

            return true;
        }


        private static string[] BuildLabels(Component[] components)
        {
            var labels = new string[components.Length];

            for (int i = 0; i < components.Length; i++)
            {
                Type type = components[i].GetType();
                int sameTypeBefore = 0;

                for (int j = 0; j < i; j++)
                {
                    if (components[j].GetType() == type) sameTypeBefore++;
                }

                string typeName = ObjectNames.NicifyVariableName(type.Name);

                labels[i] = sameTypeBefore == 0 ? typeName : $"{typeName} ({sameTypeBefore + 1})";
            }

            return labels;
        }
        #endregion
    }
}
#endif
