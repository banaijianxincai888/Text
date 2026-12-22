using UnityEngine;

namespace ns.Net
{
    /// <summary>
    /// 战利品靠近自发光闪烁脚本（纯本地视觉组件，无需继承 NetworkBehaviour）
    /// 同时兼容联机（追踪 NetPlayerCore.Local）与单机（回退 PlayerCore.Instance）
    /// </summary>
    public class NetMaterialEmission : MonoBehaviour
    {
        [Header("Emission Blink Settings")]
        public bool enableBlink = true;
        public float blinkSpeed = 5f;
        [ColorUsage(true, true)]
        public Color emissionColor = new Color(25f / 255f, 25f / 255f, 25f / 255f);
        public float minIntensity = 0f;
        public float maxIntensity = 5f;

        [Header("Player Detection")]
        public float detectionRadius = 5f;
        public Transform playerTransform;

        [Header("Renderer List (自动获取子物体)")]
        public Renderer[] renderers; // 可手动拖拽，留空则自动获取所有子物体 Renderer

        private MaterialPropertyBlock[] mpbs; // 每个 Renderer 对应一个属性块（零材质实例化）
        private static readonly int EmissionColorID = Shader.PropertyToID("_EmissionColor");

        private bool isPlayerInRange = false;
        private bool wasPlayerInRange = false;

        // 【改动点 1】将 Renderer 与 MaterialPropertyBlock 初始化从 Start 提前到 Awake：
        // 避免中途加入（Late-Join）的客户端在 NetLoot.OnNetworkSpawn 中禁用本脚本时，MPB 尚未初始化
        private void Awake()
        {
            if (renderers == null || renderers.Length == 0)
            {
                renderers = GetComponentsInChildren<Renderer>(true);
            }

            if (renderers == null || renderers.Length == 0)
            {
                Debug.LogWarning($"[{gameObject.name}] MaterialEmission: 未找到任何 Renderer，自发光闪烁功能禁用。", this);
                mpbs = null;
                return;
            }

            mpbs = new MaterialPropertyBlock[renderers.Length];
            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i] != null)
                {
                    mpbs[i] = new MaterialPropertyBlock();
                    renderers[i].GetPropertyBlock(mpbs[i]);
                }
            }

            ResetEmissionState();
        }

        // 【改动点 2】新增 OnDisable：当 NetLoot 被拾取禁用本脚本或物体隐藏时，立刻熄灭自发光防残留
        private void OnDisable()
        {
            ResetEmissionState();
        }

        private void Update()
        {
            if (renderers == null || mpbs == null) return;

            // 【改动点 3】彻底移除单机 Start 里的 FindGameObjectWithTag("Player")（联机下会误绑远程队友）
            // 改为动态解析：联机优先追踪本机玩家，单机回退 PlayerCore.Instance；若本机退房销毁则熄灭发光
            if (!ResolveLocalPlayer())
            {
                if (wasPlayerInRange)
                {
                    ResetEmissionState();
                }
                return;
            }

            // 检测本机玩家距离（用平方距离避免每帧开方）
            float sqrDistance = (playerTransform.position - transform.position).sqrMagnitude;
            isPlayerInRange = sqrDistance <= detectionRadius * detectionRadius;

            if (isPlayerInRange && !wasPlayerInRange)
            {
                // 进入范围（预留局部提示/音效钩子）
            }
            else if (!isPlayerInRange && wasPlayerInRange)
            {
                SetEmission(Color.black);
            }

            wasPlayerInRange = isPlayerInRange;

            // 更新发光
            if (isPlayerInRange && enableBlink)
            {
                float t = (Mathf.Sin(Time.time * blinkSpeed) + 1f) * 0.5f;
                float intensity = Mathf.Lerp(minIntensity, maxIntensity, t);
                SetEmission(emissionColor * intensity);
            }
            else if (isPlayerInRange && !enableBlink)
            {
                SetEmission(emissionColor * maxIntensity);
            }
        }

        /// <summary>
        /// 动态获取本机玩家 Transform（兼容玩家晚于场景 Spawn、以及断线重连后角色重建）
        /// </summary>
        private bool ResolveLocalPlayer()
        {
            // 只追踪联机本机玩家，彻底删除 PlayerCore.Instance 回退，避免触发单机懒汉单例自动生成
            if (NetPlayerCore.Local == null)
            {
                playerTransform = null;
                return false;
            }

            playerTransform = NetPlayerCore.Local.transform;
            return true;
        }

        private void ResetEmissionState()
        {
            SetEmission(Color.black);
            isPlayerInRange = false;
            wasPlayerInRange = false;
        }

        /// <summary>
        /// 对所有 Renderer 设置自发光颜色
        /// </summary>
        private void SetEmission(Color color)
        {
            if (renderers == null || mpbs == null) return;

            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i] != null && mpbs[i] != null)
                {
                    mpbs[i].SetColor(EmissionColorID, color);
                    renderers[i].SetPropertyBlock(mpbs[i]);
                }
            }
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0f, 1f, 0f, 0.3f);
            Gizmos.DrawSphere(transform.position, detectionRadius);
        }
    }
}