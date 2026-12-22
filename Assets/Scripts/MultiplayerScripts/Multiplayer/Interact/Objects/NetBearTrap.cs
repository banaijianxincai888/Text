using System.Collections;
using Unity.Netcode;
using UnityEngine;
using ns;

namespace ns.Net
{
    public enum TrapState : byte { Armed, Trapped, Locked, Hidden }

    [RequireComponent(typeof(NetworkObject))]
    public class NetBearTrap : NetworkBehaviour, INetTrapOccupiable
    {
        [Header("Trap Config")]
        [Range(0.05f, 1f)] public float escapeProgressStep = 0.15f;
        [Range(0f, 0.1f)] public float escapeDecayRate = 0.02f;
        public float hurtValue = 5f;
        public float hurtInterval = 0.4f;
        public float hideDelay = 10f;

        [Header("Anim & Audio")]
        public string activePara = "Active";
        public string lockPara = "Lock";
        public AK.Wwise.Event activeSound;
        public AK.Wwise.Event lockSound;

        private readonly NetworkVariable<TrapState> state = new(
            TrapState.Armed,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server
        );

        private Animator anim;
        private Collider triggerCol;
        private Renderer[] renderers;
        private NetPlayerCore victim; // 仅 Server 维护

        // 仅受害者 Owner 本地使用的挣脱数值（不触碰任何 UI）
        private float localProgress;
        private bool escapeSent;

        // ===== INetOccupiable / INetTrapOccupiable 协议 =====
        public PlayerStateType OccupyStateType => PlayerStateType.Shake;
        public bool BlocksMovement => true;
        public bool BlocksWorldInteract => true;
        public float EscapeProgress => localProgress;

        public void OnClientBound(NetPlayerCore player)
        {
            if (player != null && player.IsOwner)
            {
                localProgress = 0f;
                escapeSent = false;
            }
        }

        public void OnClientUnbound(NetPlayerCore player)
        {
            if (player != null && player.IsOwner)
            {
                localProgress = 0f;
                escapeSent = false;
            }
        }

        public void TryHandleExitTrap(NetPlayerCore player)
        {
            if (escapeSent || player == null || !player.IsOwner || state.Value != TrapState.Trapped)
                return;

            localProgress = Mathf.Clamp01(localProgress + escapeProgressStep);
            if (localProgress >= 1f)
            {
                escapeSent = true;
                RequestEscapeRpc();
            }
        }

        public void TickEscapeDecay(float deltaTime)
        {
            if (escapeSent || localProgress <= 0f) return;

            float decay = Mathf.Clamp01(escapeDecayRate);
            if (decay <= 0f) return;

            float t = 1f - Mathf.Pow(1f - decay, deltaTime * 60f);
            localProgress = Mathf.Lerp(localProgress, 0f, t);
            if (localProgress < 0.001f) localProgress = 0f;
        }

        /// <summary>【防递归契约】由 NetPlayerCore 断线/死亡/顶替时回调：只复位夹子，不反向清玩家槽位</summary>
        public void ServerForceRelease(NetPlayerCore player)
        {
            if (!IsServer || state.Value != TrapState.Trapped) return;
            if (victim != null && victim != player) return;

            victim = null;
            LockTrap();
        }

        private void Awake()
        {
            anim = GetComponent<Animator>();
            triggerCol = GetComponent<Collider>();
            renderers = GetComponentsInChildren<Renderer>(true);
        }

        public override void OnNetworkSpawn()
        {
            state.OnValueChanged += OnStateChanged;
            ApplyState(state.Value, playAudio: false);
        }

        public override void OnNetworkDespawn()
        {
            state.OnValueChanged -= OnStateChanged;
            if (IsServer && victim != null && victim.IsSpawned && ReferenceEquals(victim.CurrentOccupiable, this))
                victim.ServerSetOccupation(null);
            victim = null;
        }

        // ===== Server 权威触发、扣血与挣脱 =====
        private void OnTriggerEnter(Collider other)
        {
            if (!IsServer || state.Value != TrapState.Armed) return;

            var player = other.GetComponentInParent<NetPlayerCore>();
            if (player == null || !player.IsSpawned || player.IsDeath.Value) return;
            if (player.IsOccupiedBy(PlayerStateType.Shake) || player.IsOccupiedBy(PlayerStateType.Hide)) return;

            if (!player.ServerSetOccupation(this, forceOverride: true)) return;

            victim = player;
            state.Value = TrapState.Trapped;
            StopAllCoroutines();
            StartCoroutine(ServerDamageRoutine());
        }

        private IEnumerator ServerDamageRoutine()
        {
            var wait = new WaitForSeconds(hurtInterval);
            while (state.Value == TrapState.Trapped)
            {
                yield return wait;
                if (victim == null || !victim.IsSpawned || victim.IsDeath.Value)
                {
                    ServerForceRelease(victim);
                    yield break;
                }
                // TODO: 接入 NetPlayerHealth 后取消注释：victim.health?.ServerTakeDamage(hurtValue, false);
                Debug.Log($"[NetBearTrap] 夹伤玩家 {victim.OwnerClientId}: -{hurtValue}");
            }
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        private void RequestEscapeRpc(RpcParams rpcParams = default)
        {
            if (state.Value != TrapState.Trapped || victim == null) return;
            if (rpcParams.Receive.SenderClientId != victim.OwnerClientId) return;

            var target = victim;
            victim = null;
            if (target.IsSpawned && ReferenceEquals(target.CurrentOccupiable, this))
                target.ServerSetOccupation(null);

            LockTrap();
        }

        private void LockTrap()
        {
            StopAllCoroutines();
            state.Value = TrapState.Locked;
            if (hideDelay >= 0f) StartCoroutine(ServerHideRoutine());
        }

        private IEnumerator ServerHideRoutine()
        {
            yield return new WaitForSeconds(hideDelay);
            state.Value = TrapState.Hidden;
        }

        // ===== 全端表现同步 =====
        private void OnStateChanged(TrapState prev, TrapState next) => ApplyState(next, playAudio: true);

        private void ApplyState(TrapState s, bool playAudio)
        {
            bool visible = s != TrapState.Hidden;
            foreach (var r in renderers)
                if (r != null) r.enabled = visible;

            if (triggerCol != null) triggerCol.enabled = (s == TrapState.Armed);
            if (anim == null) return;

            if (s == TrapState.Trapped)
            {
                anim.SetTrigger(activePara);
                if (playAudio && activeSound != null && activeSound.IsValid()) activeSound.Post(gameObject);
            }
            else if (s == TrapState.Locked)
            {
                anim.SetBool(lockPara, true);
                if (playAudio && lockSound != null && lockSound.IsValid()) lockSound.Post(gameObject);
            }
            else
            {
                anim.ResetTrigger(activePara);
                anim.SetBool(lockPara, false);
            }
        }
    }
}