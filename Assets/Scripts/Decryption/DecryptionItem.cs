using UnityEngine;

namespace ns
{
    ///summary
    ///解密交互对象
    ///summary 
    public class DecryptionItem : MonoBehaviour, IInteractable,ISolveDecryption
    {
        public DecryptionSO decryptionSO;

        public bool isSolved;

        public virtual void SolveDecryption( )
        {
            UIMangaer.Instance.bagManager.UseItem(decryptionSO.needItem, decryptionSO.needCounts);
        }

        public virtual void TryInteract()
        {
            if (!UIMangaer.Instance.bagManager.HasItem(decryptionSO.needItem) || 
                UIMangaer.Instance.bagManager.CheckitemSOCount(decryptionSO.needItem) < decryptionSO.needCounts) 
            {
                UIMangaer.Instance.decryptionManager.ActiveDecryption(this);
            }
            else
            {
                UIMangaer.Instance.decryptionManager.SolveDecryption(this);
            }
        }

        
      
    }
}

