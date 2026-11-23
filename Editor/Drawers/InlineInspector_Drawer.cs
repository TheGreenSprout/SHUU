#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine.UIElements;

using Alchemy.Editor;

using SHUU.Utils.Helpers;

using Object = UnityEngine.Object;

namespace SHUU._Editor
{
    [CustomAttributeDrawer(typeof(InlineInspectorAttribute))]
    public sealed class InlineInspector_Drawer : AlchemyAttributeDrawer
    {
        #region Variables
        public const string UssClass = "shuu-inline-inspector";


        private const int MaxNesting = 3;



        private Foldout foldout;

        private Object shown;

        private bool initialized;
        private bool built;
        #endregion




        #region Main
        public override void OnCreateElement()
        {
            if (SerializedProperty == null || SerializedProperty.propertyType != SerializedPropertyType.ObjectReference) return;

            foldout = new Foldout { value = SerializedProperty.isExpanded };
            foldout.AddToClassList(UssClass);

            foldout.RegisterValueChangedCallback(evt =>
            {
                if (evt.target != foldout) return;

                SerializedProperty.isExpanded = evt.newValue;

                if (evt.newValue) BuildContent();
            });

            foldout.RegisterCallback<AttachToPanelEvent>(_ => { if (foldout.value) BuildContent(); });

            VisualElement parent = TargetElement.parent;
            parent.Insert(parent.IndexOf(TargetElement) + 1, foldout);

            TargetElement.TrackPropertyValue(SerializedProperty, _ => Refresh());
            Refresh();
        }
        #endregion



        #region Logic
        private void Refresh()
        {
            Object current = SerializedProperty.hasMultipleDifferentValues ? null : SerializedProperty.objectReferenceValue;

            if (initialized && current == shown) return;

            initialized = true;
            shown = current;
            built = false;

            foldout.Clear();
            foldout.userData = current;
            foldout.style.display = current == null ? DisplayStyle.None : DisplayStyle.Flex;

            if (current == null) return;

            string label = ((InlineInspectorAttribute)Attribute).Label ?? $"{SerializedProperty.displayName} Values";
            foldout.text = $"{label} ({current.name})";

            if (foldout.value && foldout.panel != null) BuildContent();
        }

        private void BuildContent()
        {
            if (built || shown == null) return;

            built = true;

            string problem = NestingProblem();

            if (problem != null) foldout.Add(new HelpBox(problem, HelpBoxMessageType.None));
            else foldout.Add(new InspectorElement(shown));
        }

        private string NestingProblem()
        {
            int depth = 0;

            for (VisualElement element = foldout.parent; element != null; element = element.parent)
            {
                if (!element.ClassListContains(UssClass)) continue;

                if ((element.userData as Object) == shown) return "Already shown above.";
                if (++depth >= MaxNesting) return "Nested too deep to show here. Select the object to edit it.";
            }

            return null;
        }
        #endregion
    }
}
#endif
