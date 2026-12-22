using UnityEngine;

namespace ns.Net
{   
	///summary
	///保险丝战利品
	///summary 
	public class NetLootFuse : NetLoot
	{
		public QuestTipSO questTipSO;

        protected override void OnClientPickedUp(NetPlayerCore picker, bool isLocalPicker)
        {
			if (!isLocalPicker) return;
			NetUIManager.Instance.GetHUD<NetQuestTipUI>()?.ShowTip(questTipSO); 
        }



  	}
}

