using UnityEngine;

using Alchemy.Inspector;
using SHUU.Utils.Globals;

namespace SHUU.Utils
{
    public class TooltipInvoker : MonoBehaviour
    {
        #region Variables
        [Title("Tooltip Invoker")]
        [SerializeField, Min(0f)] protected float delay = 0.5f;
        [SerializeField] protected ITooltip tooltip;



        // Internal
        private SHUU_Timer timer = null;

        private bool isHovering = false;
        private bool tooltipActive = false;
        #endregion




        #region Main
        protected virtual void Update()
        {
            if (isHovering || timer == null) return;

            timer.Cancel(true);
            timer = null;
        }


        protected void OnHover()
        {
            isHovering = true;

            timer = SHUU_Time.Timer(delay, () => {
                tooltip?.ShowTooltip();
                tooltipActive = true;
            });
        }

        protected void OnHoverEnd()
        {
            isHovering = false;

            if (tooltipActive)
            {
                tooltipActive = false;
                tooltip?.HideTooltip();

                timer.Cancel(true);
                timer = null;
            }
        }
        #endregion
    }
}
