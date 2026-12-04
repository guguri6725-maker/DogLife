using UnityEngine;

namespace DogLife
{
    // 분풀이의 막은 피해를 흡수하지 않습니다. 유효 피격 횟수를 공격력과 막의 색으로 바꿉니다.
    [DisallowMultipleComponent, DefaultExecutionOrder(410)]
    public sealed class ValleyFurySkill : MonoBehaviour
    {
        public ValleyCastAnimationPreview state;
        public ValleySplitBlades loadout;
        public MeshRenderer shell;
        public Vector3 shellOffset = new Vector3(0, -.2f, 0);
        [Min(.1f)] public float shellDiameter = 2.5f;
        [Min(.01f)] public float growSeconds = .35f;
        [Min(.1f)] public float chargeSeconds = 4, lingerSeconds = 4;
        [Min(0)] public float cooldown = 18;
        const int MaximumStacks = 5;
        const float DamageBonusPerStack = .1f;
        [Header("씬 테스트")]
        [Tooltip("SpringValley 솔로 씬에서 장착 여부와 관계없이 Q로 분풀이를 테스트합니다. 테스트 후 끄세요.")]
        public bool sceneTestQ;
        [Tooltip("장착한 분풀이를 플레이 중 한 번 실행합니다.")] public bool playOnce;
        ValleyNetworkActor actor;
        CombatHealth subscribedHealth;
        MaterialPropertyBlock properties;
        float expires, readyAt, hitAt = -100, shownCharge;
        Vector3 hitPosition;
        int stacks, hitRevision;
        bool awaiting;
        float requestedAt;

        // 씬의 테스트 옵션만 Q를 우선 사용합니다. 저장된 장착과 네트워크 입력은 바꾸지 않습니다.
        bool SceneTestQActive => sceneTestQ && !ValleyNetworkRules.Active && !actor
            && gameObject.scene.path == "Assets/Scenes/SpringValley/SpringValley.unity";
        internal int EquippedSlot => SceneTestQActive ? 0 : loadout ? loadout.EquippedSkills.SlotOf(ValleyActiveSkill.Fury) : -1;
        // 임시 Q 테스트에서만 막을 20초 유지하고, 일반 장착/멀티의 지속시간은 보존합니다.
        public float ChargeSeconds => SceneTestQActive ? 20f : chargeSeconds;
        public float TotalSeconds => ChargeSeconds + lingerSeconds;
        public float Remaining => !state || !state.health || state.health.Dead ? 0
            : ValleyNetworkRules.Active ? (actor && actor.Ready ? actor.FuryRemaining : 0)
            : Mathf.Max(0, expires - Time.time);
        public float ShellRemaining => Mathf.Max(0, Remaining - lingerSeconds);
        public int Stacks => Remaining > 0 ? stacks : 0;
        public float Charge => Stacks / (float)MaximumStacks;
        public float DamageMultiplier => 1 + Stacks * DamageBonusPerStack;
        public float EffectRemaining => ShellRemaining > 0 || Charge > 0 ? Remaining : 0;
        public float CooldownRemaining => ValleyNetworkRules.Active
            ? (actor && actor.Ready ? actor.FuryCooldownRemaining : 0) : Mathf.Max(0, readyAt - Time.time);
        internal int HitRevision => hitRevision;
        internal Vector3 HitPosition => hitPosition;

        void Awake() { actor = GetComponentInParent<ValleyNetworkActor>(); }
        void OnEnable()
        {
            subscribedHealth = state ? state.health : null;
            if (subscribedHealth) subscribedHealth.HitReceived += ReceiveHit;
        }
        internal bool CanBegin() => isActiveAndEnabled && EquippedSlot >= 0 && Remaining <= 0
            && CooldownRemaining <= 0 && gameObject.scene.name != "ValleyLobby"
            && state && state.CanStartState() && (!state.potionUse || !state.potionUse.IsHolding);
        internal bool HandleInput()
        {
            if (!isActiveAndEnabled || !ValleyActiveSkills.Pressed(EquippedSlot)) return false;
            TryActivate(); return true;
        }
        public bool TryActivate()
        {
            if (awaiting || !CanBegin() || !state.CanStartSkill()) return false;
            if (ValleyNetworkRules.Active)
            {
                if (!actor || !actor.Ready || !actor.IsLocal || actor.ReturningToLobby) return false;
                awaiting = true; requestedAt = Time.unscaledTime; actor.StartFury(EquippedSlot);
            }
            else
            {
                BeginAuthority(); expires = Time.time + TotalSeconds; readyAt = Time.time + cooldown;
            }
            return true;
        }
        internal void BeginAuthority()
        { awaiting = false; stacks = 0; shownCharge = 0; hitAt = -100; }
        internal void Reject() { awaiting = false; }
        void ReceiveHit(float damage, Vector3 contact)
        {
            // 피해량과 무관하게 유효 피격 1회당 1스택입니다. 기존 보호막이 흡수한 피격도 포함합니다.
            if (!ValleyNetworkRules.CanDamage || ShellRemaining <= 0 || damage <= 0) return;
            stacks = Mathf.Min(MaximumStacks, stacks + 1);
            hitAt = Time.time; hitPosition = contact; hitRevision++;
        }
        internal void ApplyNetwork(float value, int revision, Vector3 contact)
        {
            awaiting = false;
            // 기존 네트워크 충전 비율을 정수 스택으로 복원해 모든 플레이어에게 같은 배율을 적용합니다.
            stacks = Mathf.RoundToInt(Mathf.Clamp01(value) * MaximumStacks);
            if (revision != hitRevision) { hitAt = Time.time; hitPosition = contact; }
            hitRevision = revision;
        }
        internal void Clear() { expires = 0; stacks = 0; shownCharge = 0; awaiting = false; }
        void Update()
        {
            if (awaiting && Time.unscaledTime - requestedAt > 2) awaiting = false;
            if (playOnce) { playOnce = false; TryActivate(); }
            if (!state || !state.health || state.health.Dead) Clear();
        }
        void LateUpdate()
        {
            if (!shell) return;
            float remaining = ShellRemaining;
            shell.enabled = remaining > 0;
            if (!shell.enabled) { shownCharge = 0; return; }
            float age = ChargeSeconds - remaining;
            shownCharge = Mathf.MoveTowards(shownCharge, Charge, Time.deltaTime * 5);
            shell.transform.SetPositionAndRotation(transform.TransformPoint(shellOffset), transform.rotation);
            // 몸의 포즈는 건드리지 않고 몸 중심의 구만 같은 비율로 부드럽게 확장합니다.
            shell.transform.localScale = Vector3.one * shellDiameter * Mathf.SmoothStep(.02f, 1, Mathf.Clamp01(age / growSeconds));
            if (properties == null) properties = new MaterialPropertyBlock();
            properties.SetFloat("_Age", age);
            properties.SetFloat("_Charge", shownCharge);
            properties.SetFloat("_Strength", Mathf.Clamp01(age / .12f) * Mathf.Clamp01(remaining / .22f));
            properties.SetFloat("_HitAge", Time.time - hitAt);
            properties.SetVector("_HitPosition", hitPosition);
            shell.SetPropertyBlock(properties);
        }
        // 모든 무기의 공통 명중 경로에서 딱 한 번 배율을 적용하며, 기존 고정 1 피해도 보존합니다.
        internal static void ScaleDamage(Transform attacker, CombatHealth target, ref float amount, ref bool fullDamage)
        {
            var skill = attacker ? attacker.GetComponentInParent<ValleyFurySkill>() : null;
            if (!skill || !skill.isActiveAndEnabled || skill.DamageMultiplier <= 1) return;
            if (target.player && !fullDamage) { amount = 1; fullDamage = true; }
            amount *= skill.DamageMultiplier;
        }
        void OnDisable()
        {
            if (subscribedHealth) subscribedHealth.HitReceived -= ReceiveHit;
            subscribedHealth = null; Clear();
            if (shell) shell.enabled = false;
        }
    }
}
