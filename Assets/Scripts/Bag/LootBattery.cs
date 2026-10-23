using UnityEngine;

namespace ns
{   
	///summary
	///电池战利品
	///summary 
	public class LootBattery :Loot
	{
        public QuestTipSO firstTipForBattery;

       

        public override void AffterMethod()
        {
            if (UIMangaer.Instance.bagManager.hasPickUpBattery) return;
            UIMangaer.Instance.questTipManager.ShowQuestTip(firstTipForBattery);
            UIMangaer.Instance.bagManager.hasPickUpBattery = true;

        }
    }
}

