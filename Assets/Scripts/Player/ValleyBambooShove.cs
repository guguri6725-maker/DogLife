using UnityEngine;

namespace DogLife
{
    // 로비 Q/E 장착을 사용하며 연출 파츠와 참조는 Hierarchy/Inspector에서 연결합니다.
    [DisallowMultipleComponent, DefaultExecutionOrder(460)]
    public sealed partial class ValleyBambooShove : MonoBehaviour
    {
        public ValleyCastAnimationPreview state;
        public PlayerWeapons weapons;
        public ValleyBambooCageSkill cageSkill;
        public ValleyWhirlwindPreview whirlwind;
        public ValleySplitBlades splitBlades;
        public Transform visualRoot, bambooRoot;
        public Renderer[] bambooRenderers;
        public LineRenderer windRibbon;
        public ParticleSystem footDust, leaves, impactLeaves;
        public AudioSource pushAudio, impactAudio;
        public bool sceneTestR;
        [Min(.1f)] public float anticipation = .7f, strikeSeconds = .2f, recovery = .3f;
        [Min(0)] public float cooldown = 12, damage = 3, pushDistance = 2;
        [Min(.1f)] public float width = 3, reach = 2.5f, pushSeconds = .28f;
        [Range(.1f, 1)] public float preparationMoveMultiplier = .4f;
        public bool IsCasting { get; private set; }
        public float CooldownRemaining => ValleyNetworkRules.Active && actor && actor.Ready
            ? actor.BambooShoveCooldownRemaining : Mathf.Max(0, nextCast - Time.time);
        internal bool IsBusy => IsCasting || awaitingStart;
        internal int EquippedSlot => splitBlades ? splitBlades.EquippedSkills.SlotOf(ValleyActiveSkill.BambooShove) : -1;
        ValleyNetworkActor actor;
        bool awaitingStart, cancelRequested;
        float requestedAt;
        internal bool NetworkCancelPending => cancelRequested;
        public int LastHitCount { get; private set; }
        public Vector3 CastDirection => direction;
        float started, nextCast, previousDistance, maximumTravel;
        bool released, dispersed, impactShown;
        Vector3 direction, releaseOrigin;
        Rigidbody body;
        CapsuleCollider capsule;
        MaterialPropertyBlock properties;
        PlayerInventory inventory;
        GameObject hiddenWeapon;
        Renderer[] hiddenRenderers;
        bool[] previousHidden;
        bool SceneTest => sceneTestR && !ValleyNetworkRules.Active
            && gameObject.scene.path == "Assets/Scenes/SpringValley/SpringValley.unity";
        float Age => Time.time - started;
        internal float Duration => anticipation + strikeSeconds + recovery;
        internal bool Released => released;
        internal Vector3 ReleaseOrigin => releaseOrigin;
        internal float MaximumTravel => maximumTravel;
        Vector3 Chest => capsule ? new Vector3(transform.position.x, capsule.bounds.min.y + 1.05f, transform.position.z)
            : transform.position + Vector3.up * .1f;

        void OnEnable()
        {
            actor = GetComponentInParent<ValleyNetworkActor>();
            body = GetComponent<Rigidbody>(); capsule = GetComponent<CapsuleCollider>();
            inventory = GetComponent<PlayerInventory>();
            properties = new MaterialPropertyBlock();
            Cancel();
        }
        internal bool HandleInput()
        {
            if (!isActiveAndEnabled) return false;
            if (IsBusy) return true;
            if (!(SceneTest ? Input.GetKeyDown(KeyCode.R) : ValleyActiveSkills.Pressed(EquippedSlot))) return false;
            TryCast(); return true;
        }
        internal bool CanBeginState => (SceneTest || EquippedSlot >= 0) && !IsCasting && CooldownRemaining <= 0 && isActiveAndEnabled
            && gameObject.scene.name != "ValleyLobby" && state && state.CanStartState() && state.motor.Grounded && !state.motor.IsDashing
            && visualRoot && bambooRoot && (!cageSkill || !cageSkill.BlocksInput)
            && (!whirlwind || !whirlwind.IsPlaying) && (!splitBlades || !splitBlades.OwnsSwordVisual)
            && (!state.potionUse || !state.potionUse.IsHolding);
        public bool TryCast()
        {
            if (IsBusy || !CanBeginState || !state.CanStartSkill() || !weapons || !weapons.readInput) return false;
            if (ValleyNetworkRules.Active)
            {
                if (!actor || !actor.Ready || !actor.IsLocal || actor.ReturningToLobby) return false;
                awaitingStart = true; requestedAt = Time.unscaledTime;
                actor.StartBambooShove(EquippedSlot); return true;
            }
            nextCast = Time.time + cooldown;
            return BeginCast(0, AimDirection());
        }
        internal bool BeginCast(float age, Vector3 heading)
        {
            if (!state || !state.bodyAnimation || !visualRoot || !bambooRoot || age >= Duration) return false;
            awaitingStart = cancelRequested = false;
            IsCasting = true; released = dispersed = impactShown = false;
            started = Time.time - age;
            LastHitCount = 0; struck.Clear(); direction = heading.normalized;
            visualRoot.gameObject.SetActive(true);
            HideHeldWeapon();
            UpdatePoseAndVisuals(age);
            if (age < anticipation) BeginShoveEffects();
            return true;
        }
        Vector3 AimDirection()
        {
            var aim = Vector3.ProjectOnPlane(weapons.AimDirection, Vector3.up);
            return aim.sqrMagnitude > .01f ? aim.normalized : state.motor.Facing;
        }
        internal bool CanContinueState => state && state.health && !state.health.Dead
            && state.motor && state.motor.isActiveAndEnabled
            && state.motor.Grounded && !state.motor.IsDashing && !state.motor.IsKnockedBack
            && !state.motor.IsMantling && !state.motor.Crouching
            && (!state.combat || !state.combat.IsAttacking) && (!state.potionUse || !state.potionUse.IsHolding);
        bool CanContinue => CanContinueState && state.motor.readInput && weapons.readInput
            && Cursor.lockState == CursorLockMode.Locked && Time.timeScale > 0
            && !ValleyInventory.BlocksInput && !SkillWindow.BlocksGameplayInput
            && !GameSettingsWindow.BlocksGameplayInput && !ValleyItemPickup.BlocksAttackFor(this)
            && !EconomyWindow.BlocksInput && !StoryBook.BlocksInput && !BossCinematicUI.Hidden && !SeasonLoadingScreen.IsLoading
            && (!state.potionUse || !state.potionUse.IsHolding);
        void Update()
        {
            if (awaitingStart && Time.unscaledTime - requestedAt > 2) awaitingStart = false;
            if (ValleyNetworkRules.Active)
            {
                if (actor && actor.Ready)
                {
                    if (actor.IsLocal && IsCasting && !CanContinue) RequestCancel();
                    actor.SyncBambooShove(this);
                }
                return;
            }
            if (!IsCasting) return;
            if (!CanContinue) { Cancel(); return; }
            AdvanceCast(Age, true);
        }
        internal void AdvanceCast(float age, bool authority)
        {
            if (!IsCasting) return;
            HideHeldWeapon();
            if (authority && age < anticipation - .15f) direction = Vector3.RotateTowards(direction, AimDirection(),
                360 * Mathf.Deg2Rad * Time.deltaTime, 0).normalized;
            if (authority && !released && age >= anticipation) Release();
            if (released)
            {
                float travel = Mathf.Lerp(Mathf.Min(.65f, maximumTravel), maximumTravel,
                    Mathf.SmoothStep(0, 1, Mathf.Clamp01((age - anticipation) / strikeSeconds)));
                // 이전 프레임부터 쓸어 저프레임에서도 짧은 타격 구간을 놓치지 않습니다.
                if (authority && previousDistance < maximumTravel) Sweep(previousDistance, travel);
                UpdateGroundWake(travel);
                previousDistance = travel;
                if (!dispersed && age >= anticipation + strikeSeconds)
                { dispersed = true; if (leaves) { leaves.transform.position = visualRoot.position; leaves.Play(); } }
            }
            UpdatePoseAndVisuals(age);
            if (age >= Duration) Finish();
        }
        void FixedUpdate()
        {
            if (!IsCasting || !CanContinue || !ValleyNetworkRules.Local(this) || !body || body.isKinematic) return;
            // 기본 이동 계산 뒤 수평 속도만 조절합니다. 중력과 지면 충돌은 기존 모터가 처리합니다.
            float multiplier = Age < anticipation ? preparationMoveMultiplier
                : Mathf.Lerp(0, 1, Mathf.InverseLerp(anticipation + strikeSeconds, Duration, Age));
            var velocity = body.linearVelocity;
            body.linearVelocity = new Vector3(velocity.x * multiplier, velocity.y, velocity.z * multiplier);
        }
        void Release()
        {
            ApplyRelease(Chest, direction, FindTravelLimit(Chest, direction));
            Sweep(.4f, previousDistance);
        }
        internal void ApplyRelease(Vector3 origin, Vector3 heading, float travel)
        {
            if (released) return;
            released = true; releaseOrigin = origin; direction = heading; maximumTravel = travel;
            previousDistance = Mathf.Min(.65f, maximumTravel);
            ReleaseShoveEffects();
            if (pushAudio) pushAudio.Play();
            if (footDust)
            { footDust.transform.SetPositionAndRotation(Chest - Vector3.up * .95f, Quaternion.LookRotation(direction)); footDust.Play(); }
        }
        internal void SetNetworkHeading(Vector3 heading) { direction = heading; }
        void UpdatePoseAndVisuals(float age)
        {
            state.motor.FaceForAttack(direction);
            state.bodyAnimation.SetBambooShovePose(age, anticipation, strikeSeconds, recovery);
            float prepare = Mathf.SmoothStep(0, 1, Mathf.Clamp01(age / anticipation));
            float fade = 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(anticipation + strikeSeconds, Duration, age));
            float appear = Mathf.SmoothStep(0, 1, Mathf.Clamp01(age / .13f));
            float distance = released ? previousDistance : Mathf.Lerp(.95f, .65f, prepare);
            visualRoot.SetPositionAndRotation((released ? releaseOrigin : Chest) + direction * distance,
                Quaternion.LookRotation(direction));
            bambooRoot.localScale = Vector3.one * Mathf.Lerp(.86f, 1, appear);
            properties.Clear(); properties.SetFloat("_Alpha", appear * fade);
            properties.SetFloat("_Damage", 0); properties.SetFloat("_Hit", 0);
            properties.SetColor("_GhostTint", Color.white);
            foreach (var renderer in bambooRenderers) if (renderer)
            { renderer.enabled = true; renderer.SetPropertyBlock(properties); }
            if (windRibbon)
            {
                windRibbon.enabled = released && age < anticipation + strikeSeconds + .12f;
                properties.Clear(); properties.SetFloat("_Strength", fade * .8f);
                windRibbon.SetPropertyBlock(properties);
            }
            UpdateWindAccents(age, fade);
        }
        void HideVisuals()
        {
            if (bambooRenderers != null) foreach (var r in bambooRenderers) if (r) r.enabled = false;
            if (windRibbon) windRibbon.enabled = false;
            if (windAccents != null) foreach (var line in windAccents) if (line) line.enabled = false;
        }
        internal void Finish()
        {
            awaitingStart = false;
            IsCasting = false;
            RestoreHeldWeapon();
            if (state && state.bodyAnimation) state.bodyAnimation.ClearBambooShovePose();
            HideVisuals();
            if (chargeLeaves) chargeLeaves.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }
        void HideHeldWeapon()
        {
            var visual = inventory ? inventory.EquippedVisual : null;
            if (visual == hiddenWeapon) return;
            RestoreHeldWeapon(); hiddenWeapon = visual;
            if (!visual) return;
            // 장착 상태는 그대로 두고 밀치는 동안 기존 무기 렌더러만 잠깐 숨깁니다.
            hiddenRenderers = visual.GetComponentsInChildren<Renderer>(true);
            previousHidden = new bool[hiddenRenderers.Length];
            for (int i = 0; i < hiddenRenderers.Length; i++)
            { previousHidden[i] = hiddenRenderers[i].forceRenderingOff; hiddenRenderers[i].forceRenderingOff = true; }
        }
        void RestoreHeldWeapon()
        {
            if (hiddenRenderers != null) for (int i = 0; i < hiddenRenderers.Length; i++)
                if (hiddenRenderers[i]) hiddenRenderers[i].forceRenderingOff = previousHidden[i];
            hiddenWeapon = null; hiddenRenderers = null; previousHidden = null;
        }
        public void Cancel()
        {
            Finish();
            if (footDust) footDust.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            if (leaves) leaves.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            if (impactLeaves) impactLeaves.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ClearShoveEffects();
        }
        void RequestCancel()
        {
            if (IsBusy && !cancelRequested && actor && actor.Ready && actor.IsLocal && actor.Runner.IsRunning)
            { cancelRequested = true; actor.CancelBambooShove(); }
            Cancel();
        }
        internal void RejectNetworkCast() { awaitingStart = cancelRequested = false; Cancel(); }
        void OnDisable() { RequestCancel(); }
        void OnApplicationFocus(bool focus) { if (!focus && IsBusy) RequestCancel(); }
    }
}
