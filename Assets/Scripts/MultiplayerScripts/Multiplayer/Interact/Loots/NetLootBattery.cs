using UnityEngine;
using ns;

namespace ns.Net
{
    /// <summary>
    /// 联机电池战利品（替代单机 LootBattery.cs）
    /// 【联机要点】仅向拾取者本人弹出一次教学提示，不广播给队友
    /// </summary>
    public class NetLootBattery : NetLoot
    {
        [Header("Battery Tip")]
        public QuestTipSO firstTipForBattery;

        protected override void OnClientPickedUp(NetPlayerCore picker, bool isLocalPicker)
        {
            // 只在拾取者自己的屏幕上弹出，且整局只弹一次（由 NetQuestTipUI.ShowTipOnce 兜底去重）
            if (!isLocalPicker) return;

            NetUIManager.Instance?.GetHUD<NetQuestTipUI>()?.ShowTipOnce(firstTipForBattery);
        }
    }
}