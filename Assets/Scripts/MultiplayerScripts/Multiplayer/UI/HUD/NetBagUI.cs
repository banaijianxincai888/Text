using UnityEngine;
using UnityEngine.InputSystem;
using ns; // 直接复用单机 BagSlot 与 ItemSO，0 修改

namespace ns.Net
{
    /// <summary>
    /// 联机背包纯表现层（挂在 Canvas 背包面板，取代单机 BagManager，严禁继承 NetworkBehaviour）
    /// 直接驱动场景中现有的单机 BagSlot[] 组件刷新显示
    /// </summary>
    public class NetBagUI : MonoBehaviour, INetPlayerHUD
    {
        [Header("UI References")]
        public CanvasGroup canvasGroup;
        [Tooltip("直接拖入场景 Canvas 下已挂载 BagSlot 的所有格子")]
        public BagSlot[] slots;

        [Header("Bag Fade Config (对齐单机 BagManager)")]
        public float bagStayDuration = 5f;
        public float bagFadeDuration = 0.3f;

        [Header("Item Name Fade Config (对齐单机 nameGroup)")]
        public float nameStayDuration = 2f;
        public float nameFadeDuration = 0.3f;

        public int SelectedIndex { get; private set; }

        [Header("Tips")]
        public QuestTipSO bagFullTip;

        private NetPlayerCore localPlayer;
        private NetPlayerBag localBag;

        private void Awake()
        {
            if (canvasGroup == null) canvasGroup = GetComponent<CanvasGroup>();

            if (canvasGroup != null)
            {
                canvasGroup.alpha = 0f;
                canvasGroup.interactable = false;
                canvasGroup.blocksRaycasts = false;
            }
        }

        public void BindLocalPlayer(NetPlayerCore player)
        {
            localPlayer = player;
            localBag = player.bag;
            SelectedIndex = 0;

            if (localBag != null)
            {
                localBag.OnLocalBagChanged += HandleBagChanged;
                localBag.OnLocalBagFull += HandleBagFull; // 新增
            }

            // 直接对接你 InputSystemAutoGenerate 中已有的 MouseWheel 动作
            if (localPlayer.InputActions != null)
                localPlayer.InputActions.Player.MouseWheel.performed += OnScrollPerformed;

            RefreshAllSlots();
            ApplySelectionState(showNamePopup: false);
        }

        public void UnbindLocalPlayer(NetPlayerCore player)
        {
            if (localBag != null)
            {
                localBag.OnLocalBagChanged -= HandleBagChanged;
                localBag.OnLocalBagFull -= HandleBagFull; // 新增
            }

            if (localPlayer?.InputActions != null)
                localPlayer.InputActions.Player.MouseWheel.performed -= OnScrollPerformed;

            localBag = null;
            localPlayer = null;

            ClearAllSlots();
            HideCanvasGroupImmediate(canvasGroup);
        }

        private void HandleBagChanged()
        {
            RefreshAllSlots();
            ApplySelectionState(showNamePopup: true);
            PulseShowBag();
        }

        private void HandleBagFull()
        {
            if (bagFullTip != null)
            {
                NetUIManager.Instance?.GetHUD<NetQuestTipUI>()?.ShowTip(bagFullTip);
            }

            // 体验加分项：满包时顺手把背包淡入显示出来，方便玩家直观看到当前占满的格子
            PulseShowBag();
        }

        /// <summary>
        /// 滚轮切换选中槽位（纯本地视觉交互，0 网络开销，方向与单机 BagManager.ShowBag 完全一致）
        /// </summary>
        private void OnScrollPerformed(InputAction.CallbackContext ctx)
        {
            if (slots == null || slots.Length == 0 || localPlayer == null) return;
            if (localPlayer.IsDeath.Value) return;
            if (NetUIManager.Instance != null && NetUIManager.Instance.IsAnyModalOpen) return;

            float scroll = ctx.ReadValue<float>();
            // 对齐单机 PlayerInputEvent：过滤滚轮回弹的 0 值
            if (Mathf.Abs(scroll) <= 0.01f) return;

            // 先隐藏旧选中格的名称与高亮
            BagSlot prevSlot = slots[SelectedIndex];
            if (prevSlot != null)
            {
                HideCanvasGroupImmediate(prevSlot.nameGroup);
                prevSlot.CancelSelected();
            }

            if (scroll > 0f)
            {
                SelectedIndex--;
                if (SelectedIndex < 0) SelectedIndex = slots.Length - 1;
            }
            else
            {
                SelectedIndex++;
                if (SelectedIndex > slots.Length - 1) SelectedIndex = 0;
            }

            ApplySelectionState(showNamePopup: true);
            PulseShowBag();
        }

        /// <summary>
        /// 将 NetPlayerBag 中的网络槽位数据单向写入单机 BagSlot 并调用其 UpdateUI()
        /// </summary>
        public void RefreshAllSlots()
        {
            if (slots == null || localBag == null) return;

            for (int i = 0; i < slots.Length; i++)
            {
                BagSlot slot = slots[i];
                if (slot == null) continue;

                NetBagSlotData data = localBag.GetSlot(i);
                ItemSO item = localBag.GetItemAt(i);

                if (data.IsEmpty || item == null)
                {
                    slot.itemSO = null;
                    slot.slotQuantity = 0;
                }
                else
                {
                    slot.itemSO = item;
                    slot.slotQuantity = data.Quantity;
                }

                // 复用单机 BagSlot.UpdateUI() 统一处理 sprite、alpha、itemName 和 maxCount > 1 数量显示
                slot.UpdateUI();
            }
        }

        private void ApplySelectionState(bool showNamePopup)
        {
            if (slots == null || slots.Length == 0) return;

            for (int i = 0; i < slots.Length; i++)
            {
                BagSlot slot = slots[i];
                if (slot == null) continue;

                if (i == SelectedIndex)
                {
                    slot.Selected();
                    if (showNamePopup && slot.itemSO != null && slot.slotQuantity > 0)
                        PulseShowItemName(slot.nameGroup);
                    else
                        HideCanvasGroupImmediate(slot.nameGroup);
                }
                else
                {
                    HideCanvasGroupImmediate(slot.nameGroup);
                    slot.CancelSelected();
                }
            }
        }

        private void ClearAllSlots()
        {
            if (slots == null) return;

            for (int i = 0; i < slots.Length; i++)
            {
                BagSlot slot = slots[i];
                if (slot == null) continue;

                HideCanvasGroupImmediate(slot.nameGroup);
                slot.itemSO = null;
                slot.slotQuantity = 0;
                slot.CancelSelected();
            }
        }

        private void PulseShowBag()
        {
            if (canvasGroup == null || NetUIManager.Instance == null) return;

            canvasGroup.alpha = 1f;
            NetUIManager.Instance.FadeCanvasGroup(canvasGroup, 0f, bagFadeDuration, holdBeforeFade: bagStayDuration);
        }

        private void PulseShowItemName(CanvasGroup nameGroup)
        {
            if (nameGroup == null || NetUIManager.Instance == null) return;

            // NetUIManager 按 CanvasGroup 实例独立索引协程，与背包整体 canvasGroup 的渐隐互不打扰
            nameGroup.alpha = 1f;
            NetUIManager.Instance.FadeCanvasGroup(nameGroup, 0f, nameFadeDuration, holdBeforeFade: nameStayDuration);
        }

        private static void HideCanvasGroupImmediate(CanvasGroup group)
        {
            if (group == null) return;

            if (NetUIManager.Instance != null)
                NetUIManager.Instance.FadeCanvasGroup(group, 0f, 0f);
            else
                group.alpha = 0f;
        }

        public ItemSO GetSelectedItem()
        {
            return localBag != null ? localBag.GetItemAt(SelectedIndex) : null;
        }
    }
}