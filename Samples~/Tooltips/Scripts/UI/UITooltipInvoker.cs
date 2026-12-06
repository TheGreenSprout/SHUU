using UnityEngine;
using UnityEngine.EventSystems;

using SHUU.Utils;

namespace SHUU.Samples.Tooltips
{
    public class UITooltipInvoker : TooltipInvoker, IPointerEnterHandler, IPointerExitHandler, IPointerMoveHandler
    {
        #region Variables
        // Public API
        public Vector2 PointerPosition { get; private set; }
        public Camera PointerCamera { get; private set; }
        #endregion




        #region Pointer
        public void OnPointerEnter(PointerEventData eventData)
        {
            ReadPointer(eventData);

            OnHover();
        }

        public void OnPointerExit(PointerEventData eventData) => OnHoverEnd();

        public void OnPointerMove(PointerEventData eventData) => ReadPointer(eventData);
        #endregion



        #region Logic
        private void ReadPointer(PointerEventData eventData)
        {
            PointerPosition = eventData.position;
            PointerCamera = eventData.enterEventCamera;
        }
        #endregion
    }
}
