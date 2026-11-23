using System;

namespace SHUU.Utils.Helpers
{
    [AttributeUsage(AttributeTargets.Field)]
    public sealed class InlineInspectorAttribute : Attribute
    {
        #region Variables
        public string Label { get; }
        #endregion




        #region Main
        public InlineInspectorAttribute(string label = null) => Label = label;
        #endregion
    }
}
