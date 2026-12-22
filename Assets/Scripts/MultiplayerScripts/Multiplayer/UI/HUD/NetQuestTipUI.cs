using System.Collections.Generic;
using TMPro;
using UnityEngine;
using ns; // 复用单机 QuestTipSO

namespace ns.Net
{
    /// <summary>
    /// 联机任务与教学提示 HUD（替代单机 QuestTipManager，不继承 NetworkBehaviour）
    /// 【优化点】内置 shownOnceTips 集合，替代单机 BagManager 中散落的 hasPickUpBattery / hasPickUpBox 等布尔值
    /// </summary>
    public class NetQuestTipUI : MonoBehaviour, INetPlayerHUD
    {
        [Header("UI References (对齐单机 QuestTipManager)")]
        public TMP_Text text;
        public CanvasGroup canvasGroup;
        public AK.Wwise.Event tipEvent;

        [Header("Fade Config")]
        public float stayDuration = 5f;
        public float fadeDuration = 0.3f;

        // 记录本局内本机已经看过的“仅提示一次”的教学 Tip，退房自动清空
        private readonly HashSet<QuestTipSO> shownOnceTips = new();

        private void Awake()
        {
            if (canvasGroup == null) canvasGroup = GetComponent<CanvasGroup>();
            HideImmediate();
        }

        public void BindLocalPlayer(NetPlayerCore localPlayer)
        {
            shownOnceTips.Clear();
            HideImmediate();
        }

        public void UnbindLocalPlayer(NetPlayerCore localPlayer)
        {
            shownOnceTips.Clear();
            HideImmediate();
        }

        /// <summary>
        /// 每次调用必显示（适用于背包已满、拾取保险丝/大门钥匙等剧情提示）
        /// </summary>
        public void ShowTip(QuestTipSO tipSO)
        {
            if (tipSO == null) return;

            if (tipEvent != null && tipEvent.IsValid())
                tipEvent.Post(gameObject);

            if (text != null)
                text.text = tipSO.description;

            if (canvasGroup != null)
            {
                canvasGroup.alpha = 1f;
                NetUIManager.Instance?.FadeCanvasGroup(canvasGroup, 0f, fadeDuration, holdBeforeFade: stayDuration);
            }
        }

        /// <summary>
        /// 每局对本机玩家仅显示一次（适用于首次拾取电池、首次搬运箱子等个人教学提示）
        /// </summary>
        public void ShowTipOnce(QuestTipSO tipSO)
        {
            if (tipSO == null || !shownOnceTips.Add(tipSO)) return;
            ShowTip(tipSO);
        }

        private void HideImmediate()
        {
            if (canvasGroup == null) return;

            if (NetUIManager.Instance != null)
                NetUIManager.Instance.FadeCanvasGroup(canvasGroup, 0f, 0f);
            else
                canvasGroup.alpha = 0f;

            canvasGroup.interactable = false;
            canvasGroup.blocksRaycasts = false;
        }
    }
}