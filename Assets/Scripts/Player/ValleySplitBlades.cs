using UnityEngine;

namespace DogLife
{
    // 기존 컴포넌트/장착 ID를 유지해 저장된 분열검을 소환 박치기로 교체합니다.
    [DisallowMultipleComponent]
    public sealed class ValleySplitBlades : MonoBehaviour
    {
        [SerializeField] ValleyShibaSummonVisual summonPrefab;
        [SerializeField] Transform formationLayout;
        [SerializeField] ValleyWhirlwindPreview whirlwindPreview;
        [SerializeField, Min(.1f)] float anticipation = .7f;
        [SerializeField, Min(1)] float chargeSpeed = 12.5f;
        [SerializeField, Min(0)] float damage = 8, cooldown = 10, knockback = 1.5f;
        [Header("박치기 후 범위 폭발")]
        [SerializeField, Min(0)] float explosionDamage = 6;
        [SerializeField, Min(.1f)] float explosionRadius = 2.5f;
        const float FadeSeconds = 1.25f, Radius = .3f;
        // 기존 분열검의 네 모서리 배치와 생성/연사 간격을 유지합니다.
        internal const int Capacity = 4;
        internal const float SplitInterval = 1f, ShotInterval = .4f;
        const float SplitRelease = .26f;
        PlayerSpiritVisual spirit;
        PlayerWeapons weapons;
        BasicWeaponCombat basicAttack;
        CombatHealth health;
        ValleyPotionUse potion;
        ValleyNetworkActor actor;
        ValleyBarkAnimationPreview barkPreview;
        [SerializeField] ValleyAxeHook axeHook;
        ValleyActiveSkills soloSkills;
        sealed class Summon
        {
            public ValleyShibaSummonVisual visual;
            public Vector3 position, origin, heading, contact;
            public float travelled, finishAge = -1;
            public bool launched, impact, networkEndApplied;
        }
        readonly Summon[] summons = new Summon[Capacity];
        readonly System.Collections.Generic.HashSet<CombatHealth> explosionTargets = new System.Collections.Generic.HashSet<CombatHealth>();
        Color tint;
        float started, nextReady, requestedAt, lastAge, releaseAge;
        int shotCount;
        Vector3 releasePoint, releaseForward;
        bool active, awaiting, released;
        internal ValleyActiveSkills EquippedSkills
        {
            get
            {
                if (ValleyNetworkRules.Active) return actor && actor.Ready ? actor.ActiveSkills : default;
                var skills = soloSkills;
                // 저장값은 건드리지 않고 임시 Q/E 입력과 HUD에 같은 테스트 장착을 보여 줍니다.
                if (barkPreview && barkPreview.SceneTestEActive)
                {
                    skills.q = ValleyActiveSkill.SplitBlades;
                    skills.e = ValleyActiveSkill.DefiantBark;
                }
                if (axeHook && axeHook.SceneTestActive) skills.q = ValleyActiveSkill.AxeHook;
                return skills;
            }
        }
        internal bool IsPreparing => awaiting || (active && !released);
        internal bool OwnsSwordVisual => IsPreparing || (active && lastAge < releaseAge + ShotInterval * (shotCount - 1));
        internal float EquippedSize => 1;
        internal Vector3 MouseHeading => Horizontal(weapons && weapons.aimCamera ? weapons.WeaponAimRay.direction
            : actor && actor.Ready ? actor.AimForward : weapons ? weapons.AimDirection : transform.forward);
        internal float Cooldown => cooldown;
        internal float Anticipation => anticipation;
        internal bool IsActive => active;
        internal bool IsReleased => released;
        internal int ReadyCount => active && !released ? CountAt(Time.time - started) : 0;
        internal int CountAt(float age) => Mathf.Clamp(1 + Mathf.FloorToInt(age / SplitInterval), 1, Capacity);
        internal Vector3 PositionAt(int index) => summons[index].position;
        internal Vector3 HeadingAt(int index) => summons[index].heading;
        internal Vector3 ContactAt(int index) => summons[index].contact;
        internal Vector3 OriginAt(int index) => summons[index].origin;
        internal float FinishAgeAt(int index) => summons[index].finishAge;
        internal bool ImpactAt(int index) => summons[index].impact;
        internal int LastHitCount { get; private set; }
        internal int LastExplosionHitCount { get; private set; }
        public float CooldownRemaining => ValleyNetworkRules.Active
            ? actor && actor.Ready ? actor.SplitCooldownRemaining : 0 : Mathf.Max(0, nextReady - Time.time);

        void Awake()
        {
            spirit = GetComponent<PlayerSpiritVisual>(); weapons = GetComponent<PlayerWeapons>();
            health = GetComponent<CombatHealth>(); basicAttack = GetComponent<BasicWeaponCombat>();
            potion = GetComponent<ValleyPotionUse>();
            actor = GetComponentInParent<ValleyNetworkActor>();
            barkPreview = GetComponent<ValleyBarkAnimationPreview>();
            if (!ValleyNetworkRules.Active) soloSkills = ValleyActiveSkills.Load(ValleyCharacterProfile.Load());
        }
        internal bool CanBegin()
        {
            if ((active && !released) || CooldownRemaining > 0 || EquippedSkills.SlotOf(ValleyActiveSkill.SplitBlades) < 0
                || !isActiveAndEnabled || !spirit || !spirit.isActiveAndEnabled || !summonPrefab
                || !formationLayout || formationLayout.childCount < Capacity || !health || health.Dead
                || gameObject.scene.name == "ValleyLobby" || (basicAttack && basicAttack.IsAttacking)
                || (potion && potion.IsHolding) || weapons.SkillCasting
                || (whirlwindPreview && whirlwindPreview.IsPlaying)) return false;
            if (!ValleyNetworkRules.Active) return true;
            return actor && actor.Ready && !actor.ReturningToLobby
                && ValleyCharacterCatalog.Shared.characters[actor.CharacterKind].id == "shiba";
        }
        internal bool HandleInput()
        {
            return ProcessInput(ValleyActiveSkills.Pressed(EquippedSkills.SlotOf(ValleyActiveSkill.SplitBlades)),
                Input.GetMouseButtonDown(0), Input.GetMouseButtonDown(1));
        }
        internal bool ProcessInput(bool skillPressed, bool primaryPressed, bool cancelPressed = false)
        {
            // 승인 대기와 차징 중 우클릭은 발사보다 먼저 처리하고 이 프레임의 공격 입력을 소비합니다.
            if (cancelPressed && IsPreparing) { TryCancelPreparation(); return true; }
            if (awaiting) return true;
            // 발사 클릭을 여기서 소비해 기본 공격이 함께 나가지 않게 합니다.
            if (active && !released)
            {
                if (skillPressed || primaryPressed) TryFire();
                return true;
            }
            if (!skillPressed) return false;
            TryActivate(); return true;
        }
        internal bool TryCancelPreparation()
        {
            if (!IsPreparing || InputBlocked) return false;
            if (ValleyNetworkRules.Active)
            {
                if (!actor || !actor.Ready || !actor.IsLocal) return false;
                awaiting = true; requestedAt = Time.unscaledTime;
                actor.CancelSplitBlades();
            }
            else ClearCharge();
            // 쿨타임은 발사할 때만 시작하므로 준비 취소에는 소모하지 않습니다.
            return true;
        }
        bool InputBlocked => !ValleyNetworkRules.Local(this) || Time.timeScale <= 0
            || ValleyInventory.BlocksInput || ValleyItemPickup.BlocksAttackFor(this)
            || GameSettingsWindow.BlocksGameplayInput || EconomyWindow.BlocksInput || StoryBook.BlocksInput
            || SkillWindow.BlocksGameplayInput || BossCinematicUI.Hidden || SeasonLoadingScreen.IsLoading;
        public bool TryActivate()
        {
            if (active && !released) return TryFire();
            if (awaiting || !CanBegin() || InputBlocked) return false;
            if (ValleyNetworkRules.Active)
            {
                if (!actor.HasStateAuthority) { awaiting = true; requestedAt = Time.unscaledTime; }
                actor.StartSplitBlades(EquippedSkills.SlotOf(ValleyActiveSkill.SplitBlades), MouseHeading);
            }
            else
            {
                Begin(0, SpawnPoint(MouseHeading), MouseHeading, SummonTint());
            }
            return true;
        }
        internal bool TryFire()
        {
            if (awaiting || !active || released || InputBlocked || health.Dead || (potion && potion.IsHolding)) return false;
            Ray ray = weapons.WeaponAimRay;
            if (ValleyNetworkRules.Active)
            {
                if (!actor.HasStateAuthority) { awaiting = true; requestedAt = Time.unscaledTime; }
                actor.FireSplitBlades(ray, ReadyCount);
            }
            else
            {
                float age = Time.time - started;
                Release(age, CountAt(age), ray.direction, ResolveAim(ray));
                nextReady = Time.time + cooldown;
            }
            return true;
        }
        internal Vector3 ResolveAim(Ray ray)
        {
            Vector3 point = ray.GetPoint(100); float nearest = 100;
            foreach (var hit in Physics.RaycastAll(ray, 100, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide))
            {
                if (hit.distance >= nearest || hit.transform.IsChildOf(transform) || !MonsterHurtbox.Accepts(hit.collider)) continue;
                if (hit.collider.isTrigger && !hit.collider.GetComponentInParent<CombatHealth>()) continue;
                nearest = hit.distance; point = hit.point;
            }
            return point;
        }
        internal Color SummonTint()
        {
            if (actor && actor.Ready)
            {
                int rgb = actor.CharacterColor == 0 ? 0xAB6630 : actor.CharacterColor - 1;
                return new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);
            }
            var profile = ValleyCharacterProfile.Load();
            return profile != null && ValleyCharacterProfile.TryColor(profile.hex, out var value)
                ? value : new Color(.67f, .40f, .19f);
        }
        internal Vector3 SpawnPoint(Vector3 direction)
        { return FormationPoint(0, Horizontal(direction)); }
        Vector3 FormationPoint(int index, Vector3 direction)
        {
            // 분열검의 우상/좌상/좌하/우하 위치를 Hierarchy의 네 기준점으로 보관합니다.
            Vector3 local = formationLayout.GetChild(index).localPosition;
            var point = spirit.SwordCentre + Vector3.Cross(Vector3.up, direction) * local.x
                + direction * local.z + Vector3.up * local.y;
            point.y = Mathf.Max(spirit.SwordFloor + .38f, point.y);
            return point;
        }
        internal void Begin(float age, Vector3 origin, Vector3 direction, Color color)
        {
            ClearCharge();
            if (!summonPrefab) return;
            tint = color; started = Time.time - age; lastAge = age; releaseAge = -1; shotCount = 0;
            active = true; released = false; LastHitCount = LastExplosionHitCount = 0;
            spirit.StowSword();
            DrawFormation(age, Horizontal(direction));
        }
        Summon EnsureSummon(int index, Vector3 direction)
        {
            if (summons[index] != null) return summons[index];
            var s = new Summon { position = FormationPoint(index, direction), heading = direction };
            // Hierarchy에서 만든 프리팹을 재생할 때만 복제합니다.
            s.visual = Instantiate(summonPrefab, s.position, FlightRotation(direction));
            s.visual.gameObject.SetActive(true); s.visual.Configure(tint);
            PlaceVisual(s);
            summons[index] = s;
            return s;
        }
        void DrawFormation(float age, Vector3 direction)
        {
            for (int i = 0; i < Capacity; i++)
            {
                float birth = i == 0 ? 0 : (i - 1) * SplitInterval + SplitRelease * SplitInterval;
                if (age < birth) continue;
                bool isNew = summons[i] == null;
                var s = EnsureSummon(i, direction);
                s.position = FormationPoint(i, direction); s.heading = direction;
                PlaceVisual(s);
                // 첫 소환은 .24초, 이후 분열은 기존 .26~1 구간에 걸쳐 모습을 갖춥니다.
                float duration = i == 0 ? .24f : SplitInterval * (1 - SplitRelease);
                s.visual.Present(Mathf.Clamp01((age - birth) / duration) * anticipation, anticipation, -1, false);
                if (isNew && age - birth < .15f) GameAudio.Play("Synthesis_Material_Add", s.position, .4f, .85f + i * .13f);
            }
        }
        internal void Release(float age, int count, Vector3 direction, Vector3 point)
        {
            if (!active || released) return;
            awaiting = false; released = true; releaseAge = age; shotCount = Mathf.Clamp(count, 1, CountAt(age));
            releasePoint = point; releaseForward = direction.normalized;
            for (int i = 0; i < Capacity; i++)
            {
                if (i >= shotCount)
                {
                    if (summons[i] != null && summons[i].visual) Destroy(summons[i].visual.gameObject);
                    summons[i] = null; continue;
                }
                var s = EnsureSummon(i, Horizontal(direction));
                PrepareLaunch(s, i, 0);
            }
        }
        internal void SetLaunch(int index, Vector3 position, Vector3 direction)
        {
            var s = summons[index];
            s.origin = position; s.heading = direction.normalized;
            if (s.finishAge < 0) s.position = position + s.heading * s.travelled;
        }
        static Vector3 ShotDirection(Vector3 origin, Vector3 point, Vector3 forward)
        {
            var delta = point - origin;
            return delta.sqrMagnitude > .000001f && Vector3.Dot(delta, forward) > 0 ? delta.normalized : forward;
        }
        void PrepareLaunch(Summon s, int index, float untilShot)
        {
            // 아직 발사되지 않은 소환체는 원래 검처럼 플레이어를 따라오며 살짝 뒤로 당깁니다.
            var position = FormationPoint(index, Horizontal(releaseForward));
            if (index > 0) position -= ShotDirection(position, releasePoint, releaseForward)
                * (.2f * Mathf.SmoothStep(0, 1, 1 - untilShot / .12f));
            s.origin = s.position = weapons.SafeLaunchOrigin(position);
            s.heading = ShotDirection(s.position, releasePoint, releaseForward);
        }
        static Quaternion FlightRotation(Vector3 direction) => Quaternion.LookRotation(direction,
            Mathf.Abs(Vector3.Dot(direction, Vector3.up)) > .98f ? Vector3.forward : Vector3.up);
        static void PlaceVisual(Summon s)
        {
            var rotation = FlightRotation(s.heading);
            // 기존 검 중심을 비행 기준으로 쓰되 강아지의 발바닥은 그 아래 빛길에 놓습니다.
            s.visual.transform.SetPositionAndRotation(s.position - rotation * Vector3.up * .32f, rotation);
        }
        internal void RejectRequest() { awaiting = false; }
        internal void ClearCharge()
        {
            awaiting = active = released = false;
            for (int i = 0; i < Capacity; i++)
            {
                if (summons[i] != null && summons[i].visual) Destroy(summons[i].visual.gameObject);
                summons[i] = null;
            }
        }
        void LateUpdate()
        {
            if (awaiting && Time.unscaledTime - requestedAt > 2) awaiting = false;
            if (ValleyNetworkRules.Active)
            {
                if (actor && actor.Ready) actor.SyncSplitCharge(this);
                return;
            }
            if (!active) return;
            if (health.Dead || !spirit.isActiveAndEnabled || (potion && potion.IsHolding)) { ClearCharge(); return; }
            Advance(Time.time - started, true);
        }
        internal void Advance(float age, bool authority)
        {
            if (!active) return;
            lastAge = age;
            if (!released) { DrawFormation(age, MouseHeading); return; }
            bool finished = true;
            for (int i = 0; i < shotCount; i++)
            {
                var s = summons[i];
                float fireAt = releaseAge + ShotInterval * i;
                if (!s.launched && authority) PrepareLaunch(s, i, fireAt - age);
                if (age >= fireAt && !s.launched)
                {
                    s.launched = true;
                    PlaceVisual(s);
                    s.visual.TakeOff(true);
                    if (age < fireAt + .2f) GameAudio.Play("SwordAttack", s.position, .45f, .75f + i * .08f);
                }
                AdvanceSummon(s, age, fireAt, authority);
                if (s.finishAge < 0 || age - s.finishAge < FadeSeconds) finished = false;
                else if (s.visual) Destroy(s.visual.gameObject);
            }
            // 최종 충돌 상태는 방장이 전송할 때까지 남기고 보이는 복제본만 정리합니다.
            if (finished)
            {
                active = false;
                foreach (var s in summons) if (s != null && s.visual) Destroy(s.visual.gameObject);
            }
        }
        void AdvanceSummon(Summon s, float age, float fireAt, bool authority)
        {
            if (!s.visual) return;
            float elapsed = Mathf.Max(0, age - fireAt);
            if (s.launched && s.finishAge < 0)
            {
                // 바닥으로 끌어내리지 않고 원래 검처럼 조준점까지 3차원 직선으로 달립니다.
                float goal = elapsed * chargeSpeed;
                while (s.travelled < goal - .0001f && s.finishAge < 0)
                {
                    float step = Mathf.Min(.3f, goal - s.travelled);
                    var next = s.position + s.heading * step;
                    if (authority && Sweep(s.position, next, s.heading, out var target, out var point, out var distance))
                    {
                        s.position = Vector3.Lerp(s.position, next, Mathf.Clamp01(distance / step));
                        int previousHits = LastHitCount;
                        if (target && !target.Dead && ValleyNetworkRules.CanHit(target, this)) Strike(target, point, s.heading);
                        // 박치기와 주변 폭발은 기존처럼 각각 한 번씩 판정합니다.
                        if (Explode(point, s.heading) && LastHitCount == previousHits) ReportContact();
                        Finish(s, age, true, point); break;
                    }
                    s.position = next; s.travelled += step;
                }
                // 사거리는 제한하지 않되 아무것도 없는 맵 바깥에서만 소환체를 회수합니다.
                if (authority && s.finishAge < 0 && OutsideWorld(s.position)) Finish(s, age, false, s.position);
            }
            PlaceVisual(s);
            float visualAge = anticipation + elapsed;
            float visualEnd = s.finishAge < 0 ? -1 : anticipation + Mathf.Max(0, s.finishAge - fireAt);
            s.visual.Present(visualAge, anticipation, visualEnd, s.impact);
        }
        static bool OutsideWorld(Vector3 position)
        {
            var terrain = Terrain.activeTerrain;
            if (!terrain || !terrain.terrainData) return false;
            var bounds = new Bounds(terrain.transform.position + terrain.terrainData.size * .5f, terrain.terrainData.size);
            bounds.Expand(200);
            return !bounds.Contains(position);
        }
        static bool Walkover(Collider collider)
        {
            var surface = collider.GetComponentInParent<ValleySummonWalkoverSurface>();
            return surface && surface.isActiveAndEnabled;
        }
        bool Sweep(Vector3 from, Vector3 to, Vector3 heading, out CombatHealth target, out Vector3 point, out float distance)
        {
            var start = from + heading * .5f;
            var delta = to - from; float length = delta.magnitude;
            target = null; point = start; distance = float.PositiveInfinity;
            // 이미 머리와 겹친 상대도 첫 프레임에 처리합니다.
            foreach (var c in Physics.OverlapSphere(start, Radius, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide))
            {
                if (!Candidate(c, out var hp)) continue;
                target = hp; point = c.ClosestPoint(start); distance = 0; return true;
            }
            if (length <= .00001f) return false;
            foreach (var hit in Physics.SphereCastAll(start, Radius, delta / length, length,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide))
            {
                if (hit.distance >= distance || !Candidate(hit.collider, out var hp)) continue;
                distance = hit.distance; target = hp; point = hit.point;
            }
            return !float.IsPositiveInfinity(distance);
        }
        bool Candidate(Collider c, out CombatHealth hp)
        {
            hp = c.GetComponentInParent<CombatHealth>();
            if (c.transform.IsChildOf(transform) || !MonsterHurtbox.Accepts(c)) return false;
            if (hp) return hp != health && !hp.Dead && ValleyNetworkRules.CanHit(hp, this);
            return !c.isTrigger && !Walkover(c);
        }
        void Strike(CombatHealth target, Vector3 point, Vector3 heading)
        {
            bool accepted = false;
            System.Action<float, Vector3> receive = (amount, contact) => accepted = true;
            target.HitReceived += receive;
            try { CombatFeedback.DealDamage(target, damage, point, heading, 1.1f, transform, tint,
                useFullPlayerDamage: true, hitSlow: false, cameraFeedback: false, contactVfx: false); }
            finally { target.HitReceived -= receive; }
            if (!accepted) return;
            LastHitCount++;
            if (!target.Dead && !IsBoss(target))
            {
                var other = ValleyNetworkRules.Actor(target); var motor = target.GetComponent<PlayerMotor>();
                if (ValleyNetworkRules.Active && other) other.ApplyBambooPush(heading, knockback, .28f);
                else if (motor) motor.ApplyKnockback(heading, 2 * knockback / .28f, 0, .28f);
                else if (target.TryGetComponent<ValleyShoveReceiver>(out var receiver)) receiver.Push(heading, knockback, .28f);
            }
            ReportContact();
        }
        bool Explode(Vector3 point, Vector3 heading)
        {
            if (!ValleyNetworkRules.CanDamage || explosionDamage <= 0) return false;
            explosionTargets.Clear(); bool hitAny = false;
            var origin = point - heading * .08f;
            foreach (var collider in Physics.OverlapSphere(point, explosionRadius, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide))
            {
                if (!MonsterHurtbox.Accepts(collider)) continue;
                var target = collider.GetComponentInParent<CombatHealth>();
                if (!target || target == health || target.Dead || !ValleyNetworkRules.CanHit(target, this)
                    || explosionTargets.Contains(target)) continue;
                Vector3 contact = collider.ClosestPoint(origin);
                if (!ExplosionVisible(origin, contact)) continue;
                // 몸체에 여러 콜라이더가 있어도 한 폭발당 피해는 한 번만 적용합니다.
                explosionTargets.Add(target);
                bool accepted = false;
                System.Action<float, Vector3> receive = (amount, hit) => accepted = true;
                target.HitReceived += receive;
                Vector3 outward = Vector3.ProjectOnPlane(target.transform.position - point, Vector3.up).normalized;
                if (outward.sqrMagnitude < .01f) outward = heading;
                try { CombatFeedback.DealDamage(target, explosionDamage, contact, outward, 1.1f, transform, tint,
                    useFullPlayerDamage: true, numberGroup: 0, hitSlow: false, cameraFeedback: false, contactVfx: false); }
                finally { target.HitReceived -= receive; }
                if (accepted) { LastExplosionHitCount++; hitAny = true; }
            }
            return hitAny;
        }
        bool ExplosionVisible(Vector3 origin, Vector3 contact)
        {
            var delta = contact - origin; float distance = delta.magnitude;
            if (distance < .02f) return true;
            // 다른 적은 폭발을 가리지 않지만, 단단한 벽 너머에는 피해가 전달되지 않습니다.
            foreach (var hit in Physics.RaycastAll(origin, delta / distance, distance,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                if (hit.transform.IsChildOf(transform) || hit.collider.GetComponentInParent<CombatHealth>()) continue;
                if (hit.distance < distance - .02f) return false;
            }
            return true;
        }
        void ReportContact()
        {
            if (actor && actor.Ready && actor.HasStateAuthority) actor.ReportSummonContact();
            else ContactFeedback();
        }
        static bool IsBoss(CombatHealth target) => target.GetComponent<ForestGuardianEncounter>()
            || target.GetComponent<SpringBoarBoss>() || target.GetComponent<SpringBoarPhaseTwo>()
            || target.GetComponent<KrakenBoss>() || target.GetComponent<KrakenPhaseTwo>()
            || target.GetComponent<HarvestReaperBoss>() || target.GetComponent<FrozenKnightBoss>();
        internal void ContactFeedback()
        {
            if (!ValleyNetworkRules.Local(this)) return;
            var camera = weapons.aimCamera ? weapons.aimCamera.GetComponent<PlayerCamera>() : null;
            if (camera) camera.WeaponContact(transform, 1.1f);
        }
        void Finish(Summon s, float age, bool hit, Vector3 contact)
        {
            if (s.finishAge >= 0) return;
            s.finishAge = age; s.impact = hit; s.contact = contact;
            if (s.visual) s.visual.Finish(hit, contact);
            if (hit) GameAudio.Play("SwordHit", contact, .55f, .8f);
        }
        internal void ApplyNetworkEnd(int index, float age, Vector3 point, bool hit, Vector3 contact)
        {
            var s = summons[index];
            if (age < 0 || s == null || s.networkEndApplied) return;
            s.networkEndApplied = true;
            s.position = point; s.finishAge = -1;
            Finish(s, age, hit, contact);
        }
        static Vector3 Horizontal(Vector3 direction)
        { direction.y = 0; return direction.sqrMagnitude > .0001f ? direction.normalized : Vector3.forward; }
        void OnDisable() { ClearCharge(); }
    }
}
