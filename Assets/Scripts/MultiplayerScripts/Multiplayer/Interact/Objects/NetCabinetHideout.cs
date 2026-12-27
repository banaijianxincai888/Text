using System.Collections;
using UnityEngine;
using ns;

namespace ns.Net
{
    /// <summary>
    /// 双门储物柜藏身点：实现柜子动画参数映射与双门平滑开合表现
    /// </summary>
    public class NetCabinetHideout : NetHideout
    {
        [Header("Cabinet Door")]
        public Transform leftDoor;
        public Transform rightDoor;
        public float openAngle = 90f;
        public float openTime = 0.5f;

        private Quaternion initLeftRot;
        private Quaternion initRightRot;
        private Coroutine doorCoroutine;

        public override HideoutType HideoutType => HideoutType.Cabinet;
        protected override bool HasDoor => true;

        private void Awake()
        {
            if (leftDoor != null) initLeftRot = leftDoor.localRotation;
            if (rightDoor != null) initRightRot = rightDoor.localRotation;
        }

        public override string GetHideAnimPara(AnimPara animPara)
            => animPara != null ? animPara.hideCabinetAnim : string.Empty;

        protected override string GetFoundAnimPara(AnimPara animPara)
            => animPara != null ? animPara.isFoundCabinetAnim : string.Empty;

        public override string GetEnemySearchAnimPara(ZombieAnimPara animPara)
            => animPara?.searchPara != null && animPara.searchPara.Count > 1
                ? animPara.searchPara[1]
                : string.Empty;

        public override void OpenDoor() => StartDoorLerp(true);
        public override void CloseDoor() => StartDoorLerp(false);

        private void StartDoorLerp(bool isOpen)
        {
            if (leftDoor == null || rightDoor == null) return;
            if (doorCoroutine != null) StopCoroutine(doorCoroutine);
            doorCoroutine = StartCoroutine(DoorControlRoutine(openTime, isOpen));
        }

        private IEnumerator DoorControlRoutine(float controlTime, bool isOpen)
        {
            AK.Wwise.Event soundEvent = isOpen
                ? SoundManager.Instance?.cabinetOpen
                : SoundManager.Instance?.cabinetClose;
            soundEvent?.Post(gameObject);

            Quaternion startLeft = leftDoor.localRotation;
            Quaternion startRight = rightDoor.localRotation;
            Quaternion targetLeft = isOpen ? initLeftRot * Quaternion.Euler(0f, 0f, -openAngle) : initLeftRot;
            Quaternion targetRight = isOpen ? initRightRot * Quaternion.Euler(0f, 0f, -openAngle) : initRightRot;

            float timer = 0f;
            while (timer < controlTime)
            {
                timer += Time.deltaTime;
                float progress = Mathf.Clamp01(timer / controlTime);
                leftDoor.localRotation = Quaternion.Lerp(startLeft, targetLeft, progress);
                rightDoor.localRotation = Quaternion.Lerp(startRight, targetRight, progress);
                yield return null;
            }

            leftDoor.localRotation = targetLeft;
            rightDoor.localRotation = targetRight;
            doorCoroutine = null;
        }
    }
}