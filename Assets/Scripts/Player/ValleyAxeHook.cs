using UnityEngine;

namespace DogLife
{
    // 로비 Q/E 장착을 사용합니다. 멀티에서는 방장만 명중·포획을 판정합니다.
    [DisallowMultipleComponent, DefaultExecutionOrder(470)]
    public sealed partial class ValleyAxeHook : MonoBehaviour
    {
        public ValleyCastAnimationPreview state;
        public PlayerWeapons weapons;
        public PlayerInventory inventory;
        public PlayerSpiritVisual spirit;
        public ValleySplitBlades splitBlades;
        public ValleyWhirlwindPreview whirlwind;
        public ValleyBambooCageSkill cage;
        public LineRenderer tether, wake;
        public ParticleSystem glints, catchSparks;
        public bool sceneTestQ;
        [Min(.1f)] public float anticipation = .7f, range = 21, flightSpeed = 18;
        [Min(.1f)] public float returnSeconds = .95f, pullSeconds = .45f;
        [Min(0)] public float cooldown = 16;
        [Range(0, 1)] public float pullRatio = .7f;
        [Range(0, 2)] public float damageMultiplier = .7f;
        [Min(.05f)] public float hitRadius = .4f;
        public bool IsCasting => casting || awaitingStart;
        public float CooldownRemaining => ValleyNetworkRules.Active && actor && actor.Ready
            ? actor.AxeHookCooldownRemaining : Mathf.Max(0, nextCast - Time.time);
        public CombatHealth LastTarget { get; private set; }
        public bool LastBlocked { get; private set; }
        public float LastPullDistance { get; private set; }
        internal bool SceneTestActive => sceneTestQ && isActiveAndEnabled && !ValleyNetworkRules.Active
            && gameObject.scene.path == "Assets/Scenes/SpringValley/SpringValley.unity";
        ValleyFloatingAxe axe;
        InventoryWeapon castWeapon;
        CapsuleCollider capsule;
        ValleyNetworkActor actor;
        Vector3 heading, flatHeading, right, startHead, releaseHead, launchHead, returnStart, aimPoint, impactPoint;
        Quaternion startRotation, windupRotation, returnRotation;
        float started, nextCast, travelled, returnBeganAge, nextGlint, activePullSeconds, networkAge, requestedAt;
        bool released, returning, pullStarted, casting, awaitingStart, caught;
        const float LatchSeconds = .10f;
        Vector3 Chest => capsule ? capsule.bounds.center : transform.position + Vector3.up;
        float Age => ValleyNetworkRules.Active ? networkAge : Time.time - started;
        internal bool Released => released;
        internal int EquippedSlot => SceneTestActive ? 0 : splitBlades
            ? splitBlades.EquippedSkills.SlotOf(ValleyActiveSkill.AxeHook) : -1;
        readonly RaycastHit[] castHits = new RaycastHit[64];

        void Awake() { capsule = GetComponent<CapsuleCollider>(); actor = GetComponentInParent<ValleyNetworkActor>(); }
        internal bool HandleInput()
        {
            if (!isActiveAndEnabled) return false;
            if (IsCasting)
            {
                if (!released && Input.GetMouseButtonDown(1))
                { if (ValleyNetworkRules.Active && actor && actor.Ready) actor.CancelAxeHook(); else Cancel(); }
                return true;
            }
            if (!ValleyActiveSkills.Pressed(EquippedSlot)) return false;
            TryCast(); return true;
        }
        internal bool CanBegin => isActiveAndEnabled && EquippedSlot >= 0 && !casting && CooldownRemaining <= 0
            && state && state.CanStartState() && state.motor.Grounded && !state.motor.IsDashing
            && inventory && inventory.EquippedWeapon
            && inventory.EquippedWeapon.weaponCategory == InventoryWeapon.WeaponCategory.Axe
            && spirit && spirit.isActiveAndEnabled && weapons && (!weapons.SkillCasting || awaitingStart)
            && (!splitBlades || !splitBlades.OwnsSwordVisual) && (!whirlwind || !whirlwind.IsPlaying)
            && (!cage || !cage.BlocksInput) && (!state.potionUse || !state.potionUse.IsHolding);

        public bool TryCast()
        {
            if (IsCasting || !CanBegin || !state.CanStartSkill() || !weapons.readInput) return false;
            weapons.RefreshAimDirection();
            var direction = weapons.GetProjectileDirection(Chest).normalized;
            var aim = weapons.AimPoint;
            if (ValleyNetworkRules.Active)
            {
                if (!actor || !actor.Ready || !actor.IsLocal || actor.ReturningToLobby) return false;
                awaitingStart = true; requestedAt = Time.unscaledTime;
                actor.StartAxeHook(EquippedSlot, direction, aim);
                return true;
            }
            if (!BeginCast(0, direction, aim)) return false;
            nextCast = Time.time + cooldown;
            return true;
        }
        internal bool BeginCast(float age, Vector3 direction, Vector3 aim)
        {
            // 원격 가방 동기화가 도착하기 전에는 다른 무기로 도끼 표현을 시작하지 않습니다.
            if (!state || !state.combat || !spirit || !inventory || !inventory.EquippedWeapon
                || inventory.EquippedWeapon.weaponCategory != InventoryWeapon.WeaponCategory.Axe) return false;
            axe = state.combat.AcquireAxeForSkill(spirit);
            if (!axe || !axe.BeginSkillPose()) return false;
            awaitingStart = false;
            heading = direction.normalized;
            if (heading.sqrMagnitude < .01f) heading = state.motor.Facing;
            // 어깨에서 출발해도 화면의 조준점으로 모이도록 목표점을 따로 보존합니다.
            aimPoint = aim;
            if (Vector3.Dot(aimPoint - Chest, heading) < .1f) aimPoint = Chest + heading * range;
            flatHeading = Vector3.ProjectOnPlane(heading, Vector3.up).normalized;
            if (flatHeading.sqrMagnitude < .01f) flatHeading = state.motor.Facing;
            right = Vector3.Cross(Vector3.up, flatHeading);
            castWeapon = inventory.EquippedWeapon;
            startHead = axe.BladeCentre; startRotation = axe.model.rotation;
            windupRotation = Quaternion.AngleAxis(-65, right) * BladeRotation(Vector3.up, flatHeading);
            started = Time.time - age; networkAge = age;
            travelled = 0; released = returning = pullStarted = caught = false; LastTarget = null; LastBlocked = false;
            LastPullDistance = 0; casting = true; wakeCount = 0; nextGlint = 0;
            activePullSeconds = pullSeconds;
            state.motor.StopForAttack(); state.motor.FaceForAttack(flatHeading);
            ShowPose(age);
            return true;
        }
        internal bool CanContinueState => isActiveAndEnabled && state && state.health && !state.health.Dead
            && state.motor && state.motor.isActiveAndEnabled && !state.motor.IsKnockedBack
            && !state.motor.IsDashing && !state.motor.IsMantling && !state.motor.Crouching
            && inventory.EquippedWeapon == castWeapon && axe && axe.SkillControlled
            && (!state.potionUse || !state.potionUse.IsHolding);
        bool LocalMenusClear => !ValleyInventory.BlocksInput && !GameSettingsWindow.BlocksGameplayInput
            && !ValleyItemPickup.BlocksAttackFor(this);
        void Update()
        {
            if (awaitingStart && Time.unscaledTime - requestedAt > 2) awaitingStart = false;
            if (ValleyNetworkRules.Active || !casting) return;
            if (!CanContinueState || !LocalMenusClear) { Cancel(); return; }
            AdvanceCast(Age);
        }
        internal void AdvanceCast(float age)
        {
            networkAge = age;
            if (!released && age >= anticipation) Release();
            if (released && !returning)
            {
                float flightAge = Mathf.Max(0, age - anticipation);
                float accelerated = flightSpeed * (flightAge - .045f * (1 - Mathf.Exp(-flightAge / .045f)));
                float next = Mathf.Min(range, Mathf.Max(travelled, accelerated));
                Sweep(travelled, next);
                if (!returning)
                {
                    travelled = next;
                    if (travelled >= range) BeginReturn(FlightPoint(range));
                }
            }
            if (returning && !pullStarted && age - returnBeganAge >= LatchSeconds) BeginPull();
            if (returning && age - returnBeganAge >= ReturnDuration) Finish();
        }
        void Release()
        {
            released = true;
            WindupPose(1, out launchHead, out _);
            // 출발부터 발사 지점까지도 검사해 옆의 벽을 건너뛰어 던지지 않습니다.
            var desired = Chest + right * .55f + heading * .35f + Vector3.up * .1f;
            releaseHead = Chest;
            var delta = desired - Chest;
            if (FindContact(Chest, delta.normalized, delta.magnitude, out var hit))
            {
                // 출발점 가까이의 적도 벽으로 분류하지 않고 정상적으로 포획합니다.
                var target = hit.collider.GetComponentInParent<CombatHealth>();
                LastBlocked = !target || target.GetComponent<ValleyBambooCage>();
                if (target && !LastBlocked) Catch(target, hit.point);
                else EmitCatch(hit.point, false);
                BeginReturn(Chest + delta.normalized * Mathf.Max(0, hit.distance - .03f));
                return;
            }
            releaseHead = desired;
            var aimDelta = aimPoint - releaseHead;
            if (Vector3.Dot(aimDelta, heading) > .05f) heading = aimDelta.normalized;
            GameAudio.WeaponAttack(castWeapon, 0, releaseHead);
        }
        bool FindContact(Vector3 from, Vector3 direction, float distance, out RaycastHit closest)
        {
            closest = default;
            if (distance <= .0001f) return false;
            int count = Physics.SphereCastNonAlloc(from, hitRadius, direction, castHits, distance,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide);
            var hits = count == castHits.Length ? Physics.SphereCastAll(from, hitRadius, direction, distance,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide) : castHits;
            if (hits != castHits) count = hits.Length;
            float nearest = float.PositiveInfinity;
            for (int i = 0; i < count; i++)
            {
                var c = hits[i].collider;
                if (!c || c.transform.IsChildOf(transform)) continue;
                var hp = c.GetComponentInParent<CombatHealth>();
                if (hp)
                {
                    if (hp == state.health || hp.Dead || !MonsterHurtbox.Accepts(c)
                        || !ValleyNetworkRules.CanHit(hp, this)) continue;
                }
                else if (c.isTrigger) continue;
                if (hits[i].distance >= nearest) continue;
                nearest = hits[i].distance; closest = hits[i];
            }
            return nearest < float.PositiveInfinity;
        }
        void Sweep(float from, float to)
        {
            if (to <= from) return;
            // 보이는 출발 곡선을 잘게 검사하므로 낮은 프레임에서도 도끼가 적을 건너뛰지 않습니다.
            int steps = Mathf.Clamp(Mathf.CeilToInt((to - from) / .15f), 1, 64);
            Vector3 previous = FlightPoint(from);
            for (int i = 1; i <= steps; i++)
            {
                float distance = Mathf.Lerp(from, to, i / (float)steps);
                Vector3 next = FlightPoint(distance), delta = next - previous;
                if (FindContact(previous, delta.normalized, delta.magnitude, out var hit))
                {
                    float previousDistance = Mathf.Lerp(from, to, (i - 1) / (float)steps);
                    travelled = Mathf.Lerp(previousDistance, distance, hit.distance / Mathf.Max(.0001f, delta.magnitude));
                    var target = hit.collider.GetComponentInParent<CombatHealth>();
                    LastBlocked = !target || target.GetComponent<ValleyBambooCage>();
                    if (target && !LastBlocked) Catch(target, hit.point);
                    else EmitCatch(hit.point, false);
                    BeginReturn(previous + delta.normalized * hit.distance);
                    return;
                }
                previous = next;
            }
        }
        Vector3 FlightPoint(float distance)
        {
            const float join = 1.8f;
            if (distance >= join) return releaseHead + heading * distance;
            return Bezier(launchHead, launchHead + flatHeading * 1.1f + Vector3.up * .3f,
                releaseHead + heading * .65f, releaseHead + heading * join, Mathf.Clamp01(distance / join));
        }
        void Catch(CombatHealth target, Vector3 point)
        {
            if (!ValleyNetworkRules.CanDamage) return;
            bool accepted = false;
            System.Action<float, Vector3> receive = (amount, p) => accepted = true;
            target.HitReceived += receive;
            try
            {
                CombatFeedback.DealDamage(target, castWeapon.damage * damageMultiplier, point, heading, .7f,
                    transform, new Color(1, .73f, .25f), useFullPlayerDamage: true, hitSlow: false,
                    cameraFeedback: false, contactVfx: false, weapon: castWeapon);
            }
            finally { target.HitReceived -= receive; }
            // 회피·무적이면 당기지 않고, 보호막에 흡수된 유효 명중은 포획을 유지합니다.
            if (!accepted) return;
            LastTarget = target;
            caught = true;
            impactPoint = point;
            EmitCatch(point, true); GameAudio.WeaponHit(castWeapon, point);
            var camera = weapons.aimCamera ? weapons.aimCamera.GetComponent<PlayerCamera>() : null;
            if (camera) camera.WeaponContact(transform, .8f);
        }
        void BeginPull()
        {
            // 도끼가 몸에 걸리는 짧은 정지 뒤에 실제 이동과 회수 동작을 함께 시작합니다.
            pullStarted = true;
            var target = LastTarget;
            if (!target || target.Dead || IsBoss(target)) return;
            var delta = Vector3.ProjectOnPlane(transform.position - target.transform.position, Vector3.up);
            var col = target.GetComponent<Collider>();
            float gap = (capsule ? Mathf.Max(capsule.bounds.extents.x, capsule.bounds.extents.z) : .4f)
                + (col ? Mathf.Max(col.bounds.extents.x, col.bounds.extents.z) : .4f) + .3f;
            // 명중할 때까지 날아간 거리의 70%를 당기며, 시전자 몸 앞의 여유는 남깁니다.
            float metres = Mathf.Min(travelled * pullRatio, Mathf.Max(0, delta.magnitude - gap));
            if (metres <= .01f) return;
            activePullSeconds = Mathf.Max(pullSeconds, metres / 14f);
            var targetActor = ValleyNetworkRules.Actor(target);
            var motor = target.GetComponent<PlayerMotor>();
            var receiver = target.GetComponent<ValleyShoveReceiver>();
            // 기존 충돌을 검사하는 이동기를 역방향으로 사용해 벽·캐릭터 앞에서 멈춥니다.
            if (targetActor && ValleyNetworkRules.Active) targetActor.ApplyBambooPush(delta.normalized, metres, activePullSeconds);
            else if (motor) motor.ApplyKnockback(delta.normalized, 2 * metres / activePullSeconds, 0, activePullSeconds);
            else if (receiver)
            {
                receiver.Push(delta.normalized, metres, activePullSeconds);
                if (!receiver.IsPushed) return;
            }
            else return;
            LastPullDistance = metres;
        }
        static bool IsBoss(CombatHealth target) => target.GetComponent<ForestGuardianEncounter>()
            || target.GetComponent<SpringBoarBoss>() || target.GetComponent<SpringBoarPhaseTwo>()
            || target.GetComponent<KrakenBoss>() || target.GetComponent<KrakenPhaseTwo>()
            || target.GetComponent<HarvestReaperBoss>() || target.GetComponent<FrozenKnightBoss>();
        void BeginReturn(Vector3 point)
        {
            returning = true; returnBeganAge = Age; returnStart = point;
            returnRotation = FlightRotation(travelled);
        }
        void LateUpdate()
        {
            if (ValleyNetworkRules.Active)
            {
                if (!actor || !actor.Ready) { Cancel(); return; }
                actor.SyncAxeHook(this);
            }
            if (!casting) return;
            if (!ValleyNetworkRules.Active && (!CanContinueState || !LocalMenusClear)) { Cancel(); return; }
            ShowPose(Age);
        }
        static Quaternion BladeRotation(Vector3 handle, Vector3 edge)
            => Quaternion.LookRotation(Vector3.Cross(handle, edge).normalized, handle);
        static Vector3 Bezier(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float t)
        { float s = 1 - t; return s * s * s * a + 3 * s * s * t * b + 3 * s * t * t * c + t * t * t * d; }
        void Finish()
        {
            casting = awaitingStart = false;
            if (axe) axe.EndSkillPose();
            if (state && state.bodyAnimation) state.bodyAnimation.ClearAxeHookPose();
            if (tether) tether.enabled = false;
            if (wake) wake.enabled = false;
        }
        public void Cancel() { Finish(); }
        void OnDisable() { Cancel(); }
    }
}
