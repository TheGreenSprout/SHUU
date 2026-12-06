using UnityEngine;

using Alchemy.Inspector;

namespace SHUU.Utils
{
    public class TooltipInvoker : MonoBehaviour
    {
        #region Variables
        [Title("Tooltip Invoker")]
        [SerializeField, TextArea] protected string message;

        [SerializeField, Min(0f)] protected float delay = 0.5f;
        [SerializeField] protected bool ignoreTimeScale = true;

        [Tooltip("The tooltip that shows the message. Empty = the default tooltip.")]
        [SerializeField] protected MonoBehaviour tooltip;



        // Internal
        public static ITooltip DefaultTooltip { get; set; }


        private float timer = -1f;

        private bool isHovering = false;
        private bool tooltipActive = false;



        // Public API
        public string Message
        {
            get => message;
            set
            {
                message = value;

                if (!tooltipActive) return;

                if (string.IsNullOrEmpty(message)) Hide();
                else Tooltip?.ShowTooltip(this);
            }
        }

        public ITooltip Tooltip => tooltip is ITooltip own ? own : FallbackTooltip;

        public bool IsShowing => tooltipActive;

        protected virtual ITooltip FallbackTooltip => DefaultTooltip;
        #endregion




        #region Main
#if UNITY_EDITOR
        protected virtual void OnValidate()
        {
            if (tooltip != null && tooltip is not ITooltip) tooltip = tooltip.GetComponent<ITooltip>() as MonoBehaviour;
        }
#endif


        protected virtual void OnDisable()
        {
            isHovering = false;

            Hide();
        }


        protected virtual void Update()
        {
            if (!isHovering || tooltipActive || timer < 0f) return;

            timer -= ignoreTimeScale ? Time.unscaledDeltaTime : Time.deltaTime;

            if (timer <= 0f) Show();
        }


        #region API
        public void OnHover()
        {
            isHovering = true;
            timer = delay;
        }

        public void OnHoverEnd()
        {
            isHovering = false;

            Hide();
        }


        public void Show()
        {
            timer = -1f;

            ITooltip target = Tooltip;
            if (target == null || string.IsNullOrEmpty(message)) return;

            tooltipActive = true;
            target.ShowTooltip(this);
        }

        public void Hide()
        {
            timer = -1f;

            if (!tooltipActive) return;

            tooltipActive = false;
            Tooltip?.HideTooltip(this);
        }
        #endregion

        #endregion
    }
}
