using UnityEngine;
using UnityEngine.UI;

namespace ns.Net
{
    /// <summary>
    /// 联机体力条 HUD（无 Update，纯事件驱动）
    /// 仅在跑步消耗或非满体力恢复期间响应 OnStaminaChanged，平时零每帧开销
    /// </summary>
    public class NetStaminaUI : MonoBehaviour, INetPlayerHUD
    {
        [Header("UI References")]
        public CanvasGroup canvasGroup;
        public Image fillImage; // Image Type 设为 Filled

        [Header("Color Feedback")]
        public Color normalColor = Color.white;
        public Color exhaustedColor = new(0.9f, 0.25f, 0.25f, 1f); // 跑空后恢复到起跑门槛前变红提示

        [Header("Fade Config")]
        public float showDuration = 0.15f;
        public float hideDelay = 1.0f;    // 回满体力后停留多久再淡出
        public float hideDuration = 0.5f;

        private NetPlayerMovement localMovement;
        private bool isShowing;

        private void Awake()
        {
            if (canvasGroup != null)
            {
                canvasGroup.alpha = 0f;
                canvasGroup.interactable = false;
                canvasGroup.blocksRaycasts = false;
            }
        }

        public void BindLocalPlayer(NetPlayerCore localPlayer)
        {
            localMovement = localPlayer.movement;

            float initialStamina = localMovement != null ? localMovement.StaminaNormalized : 1f;
            bool initialExhausted = localMovement != null && localMovement.IsExhausted;
            isShowing = initialStamina < 0.999f;

            ApplyVisual(initialStamina, initialExhausted);
            if (canvasGroup != null) canvasGroup.alpha = isShowing ? 1f : 0f;

            if (localMovement != null)
                localMovement.OnStaminaChanged += HandleStaminaChanged;
        }

        public void UnbindLocalPlayer(NetPlayerCore localPlayer)
        {
            if (localMovement != null)
            {
                localMovement.OnStaminaChanged -= HandleStaminaChanged;
                localMovement = null;
            }

            isShowing = false;
            if (canvasGroup != null)
            {
                if (NetUIManager.Instance != null)
                    NetUIManager.Instance.FadeCanvasGroup(canvasGroup, 0f, 0f);
                else
                    canvasGroup.alpha = 0f;
            }
        }

        private void HandleStaminaChanged(float stamina, bool isExhausted)
        {
            ApplyVisual(stamina, isExhausted);

            // 边沿检测：只在“消耗中 <-> 回满”反转的那一次回调触发渐隐协程
            bool shouldShow = stamina < 0.999f;
            if (shouldShow != isShowing)
            {
                isShowing = shouldShow;
                if (NetUIManager.Instance != null && canvasGroup != null)
                {
                    if (isShowing)
                        NetUIManager.Instance.FadeCanvasGroup(canvasGroup, 1f, showDuration, holdBeforeFade: 0f);
                    else
                        NetUIManager.Instance.FadeCanvasGroup(canvasGroup, 0f, hideDuration, holdBeforeFade: hideDelay);
                }
            }
        }

        private void ApplyVisual(float stamina, bool isExhausted)
        {
            if (fillImage == null) return;
            fillImage.fillAmount = stamina;
            fillImage.color = isExhausted ? exhaustedColor : normalColor;
        }
    }
}