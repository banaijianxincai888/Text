using TMPEffects.Components;
using UnityEngine;
using UnityEngine.UI;

namespace ns.Net
{
    public class NetExitTrapUI : MonoBehaviour, INetPlayerHUD
    {
        public Slider progress;
        public CanvasGroup canvasGroup;
        public TMPAnimator tMPAnimator;
        public float fadeDuration = 0.12f;

        private void Awake()
        {
            if (canvasGroup == null) canvasGroup = GetComponent<CanvasGroup>();
            Hide(immediate: true);
        }

        public void BindLocalPlayer(NetPlayerCore localPlayer) => Hide(immediate: true);
        public void UnbindLocalPlayer(NetPlayerCore localPlayer) => Hide(immediate: true);

        public void Show()
        {
            SetProgress(0f);
            tMPAnimator?.StartAnimating();
            SetVisible(true, fadeDuration);
        }

        public void Hide(bool immediate = false)
        {
            SetProgress(0f);
            tMPAnimator?.StopAnimating();
            SetVisible(false, immediate ? 0f : fadeDuration);
        }

        public void SetProgress(float value)
        {
            if (progress != null) progress.value = Mathf.Clamp01(value);
        }

        private void SetVisible(bool visible, float duration)
        {
            if (canvasGroup == null) return;
            canvasGroup.interactable = false;
            canvasGroup.blocksRaycasts = false;

            if (NetUIManager.Instance != null)
                NetUIManager.Instance.FadeCanvasGroup(canvasGroup, visible ? 1f : 0f, duration);
            else
                canvasGroup.alpha = visible ? 1f : 0f;
        }
    }
}