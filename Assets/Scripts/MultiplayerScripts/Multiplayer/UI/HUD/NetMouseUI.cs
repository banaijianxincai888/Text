using UnityEngine;
using UnityEngine.UI;

namespace ns.Net
{
    /// <summary>
    /// 联机准星 UI（取代单机 MouseUIManager，事件驱动 0 射线轮询）
    /// </summary>
    public class NetMouseUI : MonoBehaviour, INetPlayerHUD
    {
        [Header("Crosshair Visuals")]
        public Image crosshairImage;
        public Sprite defaultSprite;
        public Sprite interactSprite;

        [Header("Scale Feedback")]
        public float defaultScale = 1f;
        public float interactScale = 1.25f;

        private NetPlayerInteractor localInteractor;

        public void BindLocalPlayer(NetPlayerCore localPlayer)
        {
            localInteractor = localPlayer.interactor;

            if (localInteractor != null)
            {
                localInteractor.OnCanInteractChanged += HandleCanInteractChanged;
                HandleCanInteractChanged(localInteractor.CanInteract);
            }
            else
            {
                HandleCanInteractChanged(false);
            }
        }

        public void UnbindLocalPlayer(NetPlayerCore localPlayer)
        {
            if (localInteractor != null)
            {
                localInteractor.OnCanInteractChanged -= HandleCanInteractChanged;
                localInteractor = null;
            }

            HandleCanInteractChanged(false);
        }

        private void HandleCanInteractChanged(bool canInteract)
        {
            if (crosshairImage != null)
            {
                if (defaultSprite != null && interactSprite != null)
                    crosshairImage.sprite = canInteract ? interactSprite : defaultSprite;

                crosshairImage.rectTransform.localScale = Vector3.one * (canInteract ? interactScale : defaultScale);
            }

           
        }
    }
}