using UnityEngine;

namespace ns.Net
{
    /// <summary>
    /// 联机本机死亡结算面板（监听 Server 权威 IsDeath，交由 NetUIManager 统一仲裁光标与输入屏蔽）
    /// </summary>
    public class NetDeathUI : MonoBehaviour, INetPlayerHUD
    {
        [Header("UI References")]
        public CanvasGroup canvasGroup;
        public float fadeInDuration = 0.8f;

        private NetPlayerCore localPlayer;

        private void Awake()
        {
            SetPanelVisibleImmediate(false);
        }

        public void BindLocalPlayer(NetPlayerCore player)
        {
            localPlayer = player;
            localPlayer.IsDeath.OnValueChanged += HandleDeathStateChanged;

            HandleDeathStateChanged(false, localPlayer.IsDeath.Value);
        }

        public void UnbindLocalPlayer(NetPlayerCore player)
        {
            if (localPlayer != null)
            {
                localPlayer.IsDeath.OnValueChanged -= HandleDeathStateChanged;
                localPlayer = null;
            }

            // 【改动点】解绑时同步向总控注销弹窗，确保状态绝对干净
            NetUIManager.Instance?.UnregisterModalClose(this);
            SetPanelVisibleImmediate(false);
        }

        private void HandleDeathStateChanged(bool previousValue, bool isDead)
        {
            if (canvasGroup == null) return;

            canvasGroup.interactable = isDead;
            canvasGroup.blocksRaycasts = isDead;

            if (isDead)
            {
                // 【改动点】不再直接修改 Cursor.lockState，统一登记为模态弹窗，避免与 ESC 暂停菜单打架
                NetUIManager.Instance?.RegisterModalOpen(this);

                if (NetUIManager.Instance != null)
                    NetUIManager.Instance.FadeCanvasGroup(canvasGroup, 1f, fadeInDuration);
                else
                    canvasGroup.alpha = 1f;
            }
            else
            {
                // 【改动点】复活/重置时向总控注销弹窗（若此时未开其他菜单，总控自动锁回鼠标）
                NetUIManager.Instance?.UnregisterModalClose(this);
                SetPanelVisibleImmediate(false);
            }
        }

        private void SetPanelVisibleImmediate(bool visible)
        {
            if (canvasGroup == null) return;
            canvasGroup.alpha = visible ? 1f : 0f;
            canvasGroup.interactable = visible;
            canvasGroup.blocksRaycasts = visible;
        }
    }
}