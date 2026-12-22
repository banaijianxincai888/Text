using UnityEngine;

namespace ns.Net
{   
	///summary
	///钥匙战利品
	///summary 
	public class NetLootKey :NetLoot
	{

		public QuestTipSO firstGetKyeTip;

        protected override void OnClientPickedUp(NetPlayerCore picker, bool isLocalPicker)
        {
			if (!isLocalPicker) return;
			NetUIManager.Instance.GetHUD<NetQuestTipUI>()?.ShowTip(firstGetKyeTip);
        }
  	}
}

