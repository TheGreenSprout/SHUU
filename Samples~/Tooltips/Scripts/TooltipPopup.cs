using UnityEngine;
using TMPro;

using Alchemy.Inspector;

using SHUU.Utils;

namespace SHUU.Samples.Tooltips
{
    public abstract class TooltipPopup<T> : MonoBehaviour, ITooltip where T : TooltipPopup<T>
    {
        #region Variables
        [Title("References")]
        [Tooltip("Shown while a message is up. Has to be a direct child of this object.")]
        [SerializeField] protected RectTransform popup;

        [SerializeField] protected TMP_Text label;


        [Title("Layout")]
        [SerializeField] protected RectOffset padding = new();

        [Tooltip("Longer messages wrap onto more lines. 0 = no limit.")]
        [SerializeField, Min(0f)] protected float maxWidth = 400f;


        [Title("Default")]
        [Tooltip("Invokers without a tooltip of their own use the default one.")]
        [SerializeField] private bool setAsDefault = true;



        // Internal
        protected TooltipInvoker current;



        // Public API
        public static T Default { get; private set; }

        public TooltipInvoker Current => current;
        #endregion




        #region Main
        protected virtual void Reset() => padding = new RectOffset(10, 10, 6, 6);


        protected virtual void Awake()
        {
            if (popup != null) popup.gameObject.SetActive(false);
        }


        protected virtual void OnEnable()
        {
            if (setAsDefault) Default = (T)this;
        }

        protected virtual void OnDisable()
        {
            if (Default == this) Default = null;

            Close();
        }


        protected virtual void LateUpdate()
        {
            if (current == null) return;

            if (!current.isActiveAndEnabled) Close();
            else Place();
        }


        #region API
        public virtual void ShowTooltip(TooltipInvoker invoker)
        {
            if (popup == null || label == null || invoker == null) return;

            current = invoker;

            popup.gameObject.SetActive(true);
            label.text = invoker.Message;

            Resize();
            Place();
        }

        public void HideTooltip(TooltipInvoker invoker)
        {
            if (invoker == current) Close();
        }
        #endregion

        #endregion



        #region Override points
        protected abstract Vector2 PopupPivot { get; }

        protected abstract void Place();
        #endregion
    


        #region Logic
        protected void Close()
        {
            current = null;

            if (popup != null) popup.gameObject.SetActive(false);
        }


        protected virtual void Resize()
        {
            Vector2 preferred = label.GetPreferredValues(label.text);

            float width = maxWidth > 0f ? Mathf.Min(preferred.x, maxWidth) : preferred.x;
            float height = label.GetPreferredValues(label.text, width, 0f).y;


            RectTransform labelRect = label.rectTransform;
            labelRect.anchorMin = Vector2.zero;
            labelRect.anchorMax = Vector2.one;
            labelRect.offsetMin = new Vector2(padding.left, padding.bottom);
            labelRect.offsetMax = new Vector2(-padding.right, -padding.top);

            popup.anchorMin = new Vector2(0.5f, 0.5f);
            popup.anchorMax = new Vector2(0.5f, 0.5f);
            popup.pivot = PopupPivot;
            popup.sizeDelta = new Vector2(Mathf.Ceil(width) + padding.horizontal, Mathf.Ceil(height) + padding.vertical);
        }
        #endregion
    }
}
