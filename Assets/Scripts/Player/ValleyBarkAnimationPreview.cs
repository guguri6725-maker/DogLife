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
        [Range(0, 1)] public float shieldHealthFraction = .2f;
        [Min(.1f)] public float shieldSeconds = 4;
        [Min(.1f)] public float radius = 4;
        [Range(0, 1)] public float slowFraction = .25f;
        [Min(.1f)] public float slowSeconds = 2;
        [Min(0)] public float cooldown = 14;
        [Tooltip("장착한 스킬을 플레이 중 한 번 실행합니다.")] public bool playOnce;
        ValleyNetworkActor actor;
        bool casting, released, awaitingStart;
        float started, nextCast, requestedAt;
        public bool IsCasting => casting || awaitingStart;
        public float CooldownRemaining => ValleyNetworkRules.Active && actor && actor.Ready
            ? actor.BarkCooldownRemaining : Mathf.Max(0, nextCast - Time.time);
        public int LastSlowedTargets { get; private set; }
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
            && (!whirlwind || !whirlwind.IsPlaying) && (!splitBlades || !splitBlades.OwnsSwordVisual)
            && (!state.potionUse || !state.potionUse.IsHolding);
        internal bool CanContinue => state && state.health && !state.health.Dead && state.motor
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
            if (effects && age < ReleaseTime) effects.Begin();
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
        internal void SetAnticipation(float age) { if (effects) effects.SetAnticipation(age / ReleaseTime); }
        internal void ShowRelease(float age = 0) { if (effects) effects.Release(radius, age); }
        internal void ReleaseAuthority()
        {
            if (!ValleyNetworkRules.CanDamage) return;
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
        }
        void OnDisable() { Stop(); if (shield) shield.Clear(); }
    }
}

