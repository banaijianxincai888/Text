using Cinemachine;
using Unity.Netcode;
using UnityEngine;

namespace ns.Net
{
    // 【联机改动点 1】继承 NetworkBehaviour，因为相机只属于本机玩家，必须用 IsOwner 隔离
    public class NetPlayerCamera : NetworkBehaviour
    {
        // 【联机改动点 2】通过局部引用访问当前玩家的 Core，不再使用 PlayerCore.Instance
        public NetPlayerCore core;
        public CinemachineVirtualCamera mainCamera;

        public CinemachineVirtualCamera followCamera; // 【新增】躲藏 / 被抓 / 死亡时切换的跟随虚拟相机
        public CinemachineVirtualCamera shakeCamera;  // 【预留】后续捕熊夹挣脱状态使用

        private const int MainCamPriority = 20;
        private const int FollowCamPriority = 30;     // 必须高于 MainCamPriority，确保启用时 CinemachineBrain 立即切镜

        private const int ShakeCamPriority = 30; // 【新增】与 FollowCam 保持同级高优先级，启用即接管画面

       

        private CinemachineVirtualCamera[] allVirtualCams;

        [HideInInspector]
        public CinemachineBasicMultiChannelPerlin noise;
        public NoiseSettings walkNoiseSettings;
        public NoiseSettings runNoiseSettings;

        [Header("View Parameters")]
        public float viewLerpSpeed = 12f;
        public float commonFOV = 50f;
        public float runningFOV = 65f;
        public float maxDownAngle = -60f;
        public float commonUpAngle = 73f;
        public float runningUpAngle = 25f;
        public float crouchUpAngle = 20f;
        public float crouchOffsetY = 1.0f;
        public float crouchOffsetZ = 0.4f;

        [Header("Crouch Camera Position")]
        public float cameraOffsetY = 1.0f;
        public float cameraOffsetZ = 0.4f;

        private float verticalRotation;
        private float targetFOV;
        private float targetMaxUpAngle;
        private float targetCamY;
        private float targetCamZ;
        private Vector3 originalLocalPos;

        private void Awake()
        {
            if (core == null) core = GetComponentInParent<NetPlayerCore>();

            // 1. 收集当前玩家节点下的所有虚拟相机，防止漏配副相机抢视角
            // 【重要修复】从 core 根节点收集，确保挂在头部骨骼或其他子节点下的 followCamera / shakeCamera 也能被统一静默
            Transform searchRoot = core != null ? core.transform : transform;
            allVirtualCams = searchRoot.GetComponentsInChildren<CinemachineVirtualCamera>(true);

            if (mainCamera == null && allVirtualCams.Length > 0)
                mainCamera = allVirtualCams[0];

            if (mainCamera != null)
                noise = mainCamera.GetCinemachineComponent<CinemachineBasicMultiChannelPerlin>();

            // 2. 打破克隆体对称性：Instantiate 瞬间先让所有虚拟相机静默，避免刚生成时抢占 Brain
            SilenceAllCameras();

            originalLocalPos = transform.localPosition;
            SetCommonView(false);
        }

        public override void OnNetworkSpawn()
        {
            if (!IsOwner)
            {
                // 远程代理（Proxy）：彻底禁用相机控制脚本，保持所有虚拟相机关闭
                SilenceAllCameras();
                enabled = false;
                return;
            }

            // 本机玩家（Owner）：激活第一人称主虚拟相机并赋予高优先级
            if (mainCamera != null)
            {
                mainCamera.Priority = MainCamPriority;
                mainCamera.enabled = true;
            }
        }

        private void SilenceAllCameras()
        {
            if (allVirtualCams == null) return;
            foreach (var vcam in allVirtualCams)
            {
                if (vcam == null) continue;
                vcam.Priority = 0;
                vcam.enabled = false;
            }
        }



        private void Update()
        {
            // 【联机改动点 3】如果不是本机玩家自己的相机，直接返回，避免计算多余插值或干扰本地相机
            if (!IsOwner || core == null || core.movement == null) return;

            // 1. 垂直俯仰控制（Pitch 只旋转本地相机节点，不需要走 NetworkTransform 同步整个身体）
            // 【架构修复】改用 !core.IsMovementBlocked，自动拦截动画锁、死亡、躲藏及未来陷阱期间的俯仰输入
            if (Cursor.lockState == CursorLockMode.Locked && !core.IsMovementBlocked)
            {
                float rawMouseY = core.movement.mouse.y * core.movement.rotateSpeed * Time.deltaTime;
                verticalRotation = Mathf.Clamp(verticalRotation - rawMouseY, maxDownAngle, targetMaxUpAngle);
                transform.localEulerAngles = new Vector3(verticalRotation, 0f, 0f);
            }

            // 2. 平滑插值 FOV 与下蹲相机高度
            float dt = Time.deltaTime * viewLerpSpeed;
            if (mainCamera != null)
                mainCamera.m_Lens.FieldOfView = Mathf.Lerp(mainCamera.m_Lens.FieldOfView, targetFOV, dt);

            transform.localPosition = Vector3.Lerp(
                transform.localPosition,
                new Vector3(originalLocalPos.x, targetCamY, targetCamZ),
                dt
            );
        }

        /// <summary>
        /// 切换跟随相机（仅负责本机虚拟相机的启停与优先级，不做其他副作用）
        /// </summary>
        public void ControlFollowCamera(bool isActive)
        {
            if (!IsOwner || followCamera == null) return;
            if (!isActive)
            {
                bool inTrans = core != null && core.anim != null && core.anim.IsInTransition(0);
                Debug.LogWarning($"[FollowCam -> 0] InTransition={inTrans}\n{System.Environment.StackTrace}");
            }

            followCamera.Priority = isActive ? FollowCamPriority : 0;
            followCamera.enabled = isActive;
        }

        /// <summary>
        /// 切换捕熊夹挣脱抖动相机（纯本地虚拟相机控制，与 ControlFollowCamera 保持对称）
        /// </summary>
        public void ControlShakeCamera(bool isActive)
        {
            if (!IsOwner || shakeCamera == null) return;

            shakeCamera.Priority = isActive ? ShakeCamPriority : 0;
            shakeCamera.enabled = isActive;
        }

        public void SetCommonView(bool isCrouch)
        {
            targetFOV = commonFOV;
            targetMaxUpAngle = isCrouch ? crouchUpAngle : commonUpAngle;
            targetCamY = isCrouch ? crouchOffsetY : originalLocalPos.y;
            targetCamZ = isCrouch ? crouchOffsetZ : originalLocalPos.z;
            if (noise != null && walkNoiseSettings != null) noise.m_NoiseProfile = walkNoiseSettings;
        }

        public void SetRunView()
        {
            targetFOV = runningFOV;
            targetMaxUpAngle = runningUpAngle;
            targetCamY = originalLocalPos.y;
            targetCamZ = originalLocalPos.z;
            if (noise != null && runNoiseSettings != null) noise.m_NoiseProfile = runNoiseSettings;
        }

        /// <summary>
        /// 恢复站立时的摄像头本地位置（对应单机版 SetCommonCameraPosition，同时还原 Y 与 Z 轴）
        /// </summary>
        public void SetCommonCameraPosition()
        {
            if (!IsOwner) return;

            float dt = Time.deltaTime * viewLerpSpeed;
            transform.localPosition = new Vector3(
                transform.localPosition.x,
                Mathf.Lerp(transform.localPosition.y, originalLocalPos.y, dt),
                Mathf.Lerp(transform.localPosition.z, originalLocalPos.z, dt)
            );
        }

        /// <summary>
        /// 设置下蹲时的摄像头本地位置（对应单机版 SetCrouchCameraPosition）
        /// </summary>
        public void SetCrouchCameraPosition()
        {
            if (!IsOwner) return;

            float dt = Time.deltaTime * viewLerpSpeed;
            transform.localPosition = new Vector3(
                transform.localPosition.x,
                Mathf.Lerp(transform.localPosition.y, cameraOffsetY, dt),
                Mathf.Lerp(transform.localPosition.z, cameraOffsetZ, dt)
            );
        }
    }
}