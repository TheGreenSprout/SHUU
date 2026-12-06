using UnityEngine;

using Alchemy.Inspector;

using SHUU.Utils;
using SHUU.Utils.Interaction;

namespace SHUU.Samples.Tooltips
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(RectTransform))]
    public class UITooltip : TooltipPopup<UITooltip>
    {
        #region Enum
        public enum UITooltipPlacement
            { Pointer, Below, Above, Left, Right }
        #endregion




        #region Variables
        [Title("Placement")]
        [SerializeField] private UITooltipPlacement placement = UITooltipPlacement.Below;

        [SerializeField] private float spacing = 5f;
        [SerializeField, ShowIf(nameof(IsPointerPlacement))] private Vector2 pointerOffset = new(10f, -20f);

        [Tooltip("Keeps the popup inside this object's rect. Stretch this object over the canvas.")]
        [SerializeField] private bool keepInside = true;



        // Internal
        private readonly Vector3[] corners = new Vector3[4];

        private RectTransform rectTransform;
        private Canvas canvas;



        // Public API
        public UITooltipPlacement Placement
        {
            get => placement;
            set => placement = value;
        }

        private bool IsPointerPlacement => placement == UITooltipPlacement.Pointer;
        #endregion




        #region Main
        protected override void Awake()
        {
            base.Awake();

            rectTransform = (RectTransform)transform;
            canvas = GetComponentInParent<Canvas>();
        }


        protected override void OnEnable()
        {
            base.OnEnable();

            if (Default == this) TooltipInvoker.DefaultTooltip = this;
        }

        protected override void OnDisable()
        {
            if (ReferenceEquals(TooltipInvoker.DefaultTooltip, this)) TooltipInvoker.DefaultTooltip = null;

            base.OnDisable();
        }


        #region API
        public override void ShowTooltip(TooltipInvoker invoker)
        {
            transform.SetAsLastSibling();

            base.ShowTooltip(invoker);
        }
        #endregion

        #endregion



        #region Logic
        protected override Vector2 PopupPivot => new(0f, 1f);


        protected override void Place()
        {
            Rect area = rectTransform.rect;
            Vector2 size = popup.sizeDelta;
            Vector2 topLeft;


            if (placement == UITooltipPlacement.Pointer || current.transform is not RectTransform target)
            {
                RectTransformUtility.ScreenPointToLocalPointInRectangle(rectTransform, PointerPosition(), PointerCamera(), out Vector2 pointer);

                topLeft = pointer + pointerOffset;
            }
            else
            {
                Rect bounds = LocalBounds(target);

                topLeft = placement switch
                {
                    UITooltipPlacement.Above => new Vector2(bounds.center.x - size.x * 0.5f, bounds.yMax + spacing + size.y),
                    UITooltipPlacement.Left => new Vector2(bounds.xMin - spacing - size.x, bounds.center.y + size.y * 0.5f),
                    UITooltipPlacement.Right => new Vector2(bounds.xMax + spacing, bounds.center.y + size.y * 0.5f),
                    _ => new Vector2(bounds.center.x - size.x * 0.5f, bounds.yMin - spacing)
                };
            }


            if (keepInside)
            {
                topLeft.x = Mathf.Clamp(topLeft.x, area.xMin, Mathf.Max(area.xMin, area.xMax - size.x));
                topLeft.y = Mathf.Clamp(topLeft.y, Mathf.Min(area.yMax, area.yMin + size.y), area.yMax);
            }

            popup.localPosition = new Vector3(topLeft.x, topLeft.y, 0f);
        }


        private Vector2 PointerPosition() => current is UITooltipInvoker invoker ? invoker.PointerPosition : Interaction_SubClasses.PointerPosition();

        private Camera PointerCamera()
        {
            if (current is UITooltipInvoker invoker && invoker.PointerCamera != null) return invoker.PointerCamera;

            Canvas root = canvas != null ? canvas.rootCanvas : null;

            return root != null && root.renderMode != RenderMode.ScreenSpaceOverlay ? root.worldCamera : null;
        }

        private Rect LocalBounds(RectTransform target)
        {
            target.GetWorldCorners(corners);

            Vector2 min = rectTransform.InverseTransformPoint(corners[0]);
            Vector2 max = rectTransform.InverseTransformPoint(corners[2]);

            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }
        #endregion
    }
}
