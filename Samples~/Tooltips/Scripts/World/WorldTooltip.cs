using UnityEngine;

using Alchemy.Inspector;

using SHUU.Utils;

namespace SHUU.Samples.Tooltips
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Canvas))]
    public class WorldTooltip : TooltipPopup<WorldTooltip>
    {
        #region Enum
        public enum WorldTooltipAnchor
            { Top, HitPoint, Pivot }
        #endregion




        #region Variables
        [Title("Placement")]
        [Tooltip("Top = above the object's collider or renderer. HitPoint = where the interaction ray hit it.")]
        [SerializeField] private WorldTooltipAnchor anchor = WorldTooltipAnchor.Top;

        [Tooltip("World offset from the anchor point.")]
        [SerializeField] private Vector3 offset = new(0f, 0.1f, 0f);


        [Title("View")]
        [Tooltip("Empty = Camera.main.")]
        [SerializeField] private Camera viewCamera;

        [SerializeField] private bool faceCamera = true;

        [Tooltip("Scales with the distance to the camera so it always looks the same size on screen.")]
        [SerializeField] private bool keepScreenSize = true;



        // Internal
        private Vector3 baseScale;



        // Public API
        public WorldTooltipAnchor Anchor
        {
            get => anchor;
            set => anchor = value;
        }
        #endregion




        #region Main
        protected override void Awake()
        {
            base.Awake();

            baseScale = transform.localScale;
        }
        #endregion



        #region Logic
        protected override Vector2 PopupPivot => new(0.5f, 0f);


        protected override void Place()
        {
            transform.position = AnchorPoint() + offset;
            popup.localPosition = Vector3.zero;


            Camera view = viewCamera != null ? viewCamera : Camera.main;
            if (view == null) return;

            if (faceCamera) transform.rotation = view.transform.rotation;

            transform.localScale = keepScreenSize ? baseScale * Vector3.Distance(view.transform.position, transform.position) : baseScale;
        }


        private Vector3 AnchorPoint()
        {
            if (anchor == WorldTooltipAnchor.HitPoint && current is InteractableTooltip hovered && hovered.HasHit) return hovered.HitPoint;

            if (anchor == WorldTooltipAnchor.Pivot) return current.transform.position;


            Bounds bounds;

            if (current.TryGetComponent(out Collider collider)) bounds = collider.bounds;
            else if (current.TryGetComponent(out Renderer renderer)) bounds = renderer.bounds;
            else return current.transform.position;

            return new Vector3(bounds.center.x, bounds.max.y, bounds.center.z);
        }
        #endregion
    }
}
