using UnityEngine;

namespace DogLife
{
    // 로비의 Q/E 장착을 사용하며, 0.7초 예고 이후의 효과는 솔로 또는 방장만 확정합니다.
    [DisallowMultipleComponent, DefaultExecutionOrder(350)]
    public sealed class ValleyBarkAnimationPreview : MonoBehaviour
    {
        public ValleyCastAnimationPreview state;
        public ValleyWhirlwindPreview whirlwind;
        public ValleySplitBlades splitBlades;
        public ValleyBarkVfx effects;
        public CombatShield shield;
        [Tooltip("연결하면 보호막·감속 대신 검·도끼 강화를 사용합니다. 미연결 원본은 보관용 짖음입니다.")]
        public ValleySwordEnhancement weaponEnhancement;
        [Range(0, 1)] public float shieldHealthFraction = .2f;
        [Min(.1f)] public float shieldSeconds = 4;
        [Min(.1f)] public float radius = 4;
        [Range(0, 1)] public float slowFraction = .25f;
        [Min(.1f)] public float slowSeconds = 2;
        [Min(0)] public float cooldown = 14;
        [Header("씬 테스트")]
        [Tooltip("SpringValley 솔로 씬에서 Q는 강아지 돌격, E는 무기 강화로 테스트합니다. 테스트 후 끄세요.")]
        public bool sceneTestE;
        [Tooltip("장착한 스킬을 플레이 중 한 번 실행합니다.")] public bool playOnce;
        ValleyNetworkActor actor;
        bool casting, released, awaitingStart;
        float started, nextCast, requestedAt;
        public bool IsCasting => casting || awaitingStart;
        public float CooldownRemaining => ValleyNetworkRules.Active && actor && actor.Ready
            ? actor.BarkCooldownRemaining : Mathf.Max(0, nextCast - Time.time);
        public int LastSlowedTargets { get; private set; }
        // 이 씬의 임시 입력만 교체하고 로비 저장 및 멀티 장착은 유지합니다.
        internal bool SceneTestEActive => sceneTestE && isActiveAndEnabled && weaponEnhancement
            && !ValleyNetworkRules.Active && !actor
            && gameObject.scene.path == "Assets/Scenes/SpringValley/SpringValley.unity";
        internal int EquippedSlot => splitBlades ? splitBlades.EquippedSkills.SlotOf(ValleyActiveSkill.DefiantBark) : -1;
        internal float ReleaseTime => state && state.bodyAnimation ? state.bodyAnimation.BarkReleaseTime : .7f;
        internal float Duration => state && state.bodyAnimation ? state.bodyAnimation.BarkDuration : .95f;

        void Awake() { actor = GetComponentInParent<ValleyNetworkActor>(); }
        internal bool HandleInput()
        {
            if (!isActiveAndEnabled) return false;
            if (ValleyActiveSkills.Pressed(EquippedSlot)) { TryPreview(); return true; }
            return IsCasting;
        }
        void Update()
        {
            if (awaitingStart && Time.unscaledTime - requestedAt > 2) awaitingStart = false;
            if (!playOnce) return;
            playOnce = false; TryPreview();
        }
        internal bool CanBegin() => !casting && EquippedSlot >= 0 && isActiveAndEnabled && CooldownRemaining <= 0
            && gameObject.scene.name != "ValleyLobby" && state && state.CanStartState()
            && state.motor.Grounded && !state.motor.IsDashing
            && (!weaponEnhancement || weaponEnhancement.HasEnhanceableWeapon)
            && (!whirlwind || !whirlwind.IsPlaying) && (!splitBlades || !splitBlades.OwnsSwordVisual)
            && (!state.potionUse || !state.potionUse.IsHolding);
        internal bool CanContinue => state && state.health && !state.health.Dead && state.motor
            && (!weaponEnhancement || weaponEnhancement.HasEnhanceableWeapon)
            && state.motor.isActiveAndEnabled && state.motor.Grounded && !state.motor.Crouching
            && !state.motor.IsDashing && !state.motor.IsKnockedBack && !state.motor.IsMantling
            && (!state.combat || !state.combat.IsAttacking)
            && (!state.potionUse || !state.potionUse.IsHolding);

        public bool TryPreview()
        {
            if (IsCasting || !CanBegin() || !state.CanStartSkill()) return false;
            if (ValleyNetworkRules.Active)
            {
                if (!actor || !actor.Ready || !actor.IsLocal || actor.ReturningToLobby) return false;
                awaitingStart = true; requestedAt = Time.unscaledTime;
                actor.StartBark(EquippedSlot);
                return true;
            }
            if (!Begin(0)) return false;
            nextCast = Time.time + cooldown;
            return true;
        }
        internal bool Begin(float age)
        {
            awaitingStart = false;
            if (!state || !state.bodyAnimation || age >= Duration || !state.bodyAnimation.TryPlayBark(age)) return false;
            casting = true; released = false; started = Time.time - age;
            if (!weaponEnhancement && effects && age < ReleaseTime) effects.Begin();
            return true;
        }
        void LateUpdate()
        {
            if (ValleyNetworkRules.Active)
            {
                if (!actor || !actor.Ready) { Stop(); return; }
                actor.SyncBark(this);
                return;
            }
            if (!casting) return;
            float age = Time.time - started;
            if (!CanContinue || (age < ReleaseTime && !state.bodyAnimation.IsBarking)) { Stop(); return; }
            SetAnticipation(age);
            if (!released && age >= ReleaseTime) { ReleaseAuthority(); ShowRelease(); released = true; }
            if (age >= Duration) Stop();
        }
        internal void SetAnticipation(float age)
        {
            if (weaponEnhancement) weaponEnhancement.Prepare(age < ReleaseTime ? age / ReleaseTime : 0);
            else if (effects) effects.SetAnticipation(age / ReleaseTime);
        }
        internal void ShowRelease(float age = 0)
        {
            if (weaponEnhancement) weaponEnhancement.CancelPreparation();
            else if (effects) effects.Release(radius, age);
        }
        internal void ReleaseAuthority()
        {
            if (!ValleyNetworkRules.CanDamage) return;
            // 새 연결은 무기 강화를 실행하고, 보관한 원본은 기존 보호막과 감속을 유지합니다.
            if (weaponEnhancement) { LastSlowedTargets = 0; weaponEnhancement.Grant(); return; }
            if (shield) shield.Grant(state.health.maxHealth * shieldHealthFraction, shieldSeconds);
            LastSlowedTargets = 0;
            foreach (var target in FindObjectsByType<ValleyBarkSlow>(FindObjectsSortMode.None))
            {
                if (!target.health || target.health == state.health || !ValleyNetworkRules.CanHit(target.health, this)) continue;
                var collider = target.GetComponent<Collider>();
                var point = collider ? collider.ClosestPoint(transform.position) : target.transform.position;
                if ((point - transform.position).sqrMagnitude > radius * radius) continue;
                if (target.Apply(1 - slowFraction, slowSeconds)) LastSlowedTargets++;
            }
        }
        internal void Stop()
        {
            awaitingStart = casting = false;
            if (state && state.bodyAnimation) state.bodyAnimation.CancelBark();
            if (effects) effects.Cancel();
            if (weaponEnhancement) weaponEnhancement.CancelPreparation();
        }
        void OnDisable() { Stop(); if (shield) shield.Clear(); }
    }
}

