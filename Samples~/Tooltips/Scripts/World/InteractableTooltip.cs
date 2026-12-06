using UnityEngine;

using SHUU.Utils;
using SHUU.Utils.Interaction;

namespace SHUU.Samples.Tooltips
{
    public class InteractableTooltip : TooltipInvoker, IfaceHitInteractable
    {
        #region Variables
        // Public API
        public Vector3 HitPoint { get; private set; }
        public bool HasHit { get; private set; }

        protected override ITooltip FallbackTooltip => WorldTooltip.Default != null ? WorldTooltip.Default : base.FallbackTooltip;
        #endregion




        #region Interaction
        public void HoverStart(bool _modifyDynamicCursor = true)
        {
            HasHit = false;

            OnHover();
        }

        public void HoverEnd(bool _modifyDynamicCursor = true) => OnHoverEnd();


        public void HoverHit(RaycastHit hit)
        {
            HitPoint = hit.point;
            HasHit = true;
        }


        public void Interact() { }
        public void ReleaseInteract() { }

        public void AltInteract() { }
        public void ReleaseAltInteract() { }
        #endregion
    }
}
