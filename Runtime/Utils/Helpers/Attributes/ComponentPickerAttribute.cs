using System;
using UnityEngine;

namespace SHUU.Utils.Helpers
{
    [AttributeUsage(AttributeTargets.Field)]
    public sealed class ComponentPickerAttribute : PropertyAttribute
    {
        #region Variables
        public Type[] Exclude { get; }
        #endregion




        #region Main
        public ComponentPickerAttribute(params Type[] exclude) => Exclude = exclude ?? Type.EmptyTypes;
        #endregion
    }
}
