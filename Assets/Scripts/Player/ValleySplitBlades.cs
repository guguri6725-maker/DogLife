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
        // 기존 분열검의 생성/연사 간격을 유지하고 최대 수만 3으로 줄입니다.
        internal const int Capacity = 3;
        internal const float SplitInterval = 1f, ShotInterval = .2f;
        const float SplitRelease = .26f;
        const float DropSeconds = .34f, DropDistance = 1.2f, RunBlendSeconds = .12f;
        const float WalkoverHeight = 8f, WalkoverLookAhead = 1.65f;
        PlayerSpiritVisual spirit;
        PlayerWeapons weapons;
        BasicWeaponCombat basicAttack;
        CombatHealth health;
        ValleyPotionUse potion;
        ValleyNetworkActor actor;
        ValleyBarkAnimationPreview barkPreview;
        [SerializeField] ValleyAxeHook axeHook;
        CapsuleCollider capsule;
        ValleyActiveSkills soloSkills;
        sealed class Summon
        {
            public ValleyShibaSummonVisual visual;
            public Vector3 position, heading, contact;
            public float travelled, dropHeight, surfaceY, finishAge = -1;
            public bool launched, landed, impact, networkEndApplied;
        }
        readonly Summon[] summons = new Summon[Capacity];
        readonly System.Collections.Generic.HashSet<CombatHealth> explosionTargets = new System.Collections.Generic.HashSet<CombatHealth>();
        readonly RaycastHit[] walkoverHits = new RaycastHit[24];
        Color tint;
        float started, nextReady, requestedAt, lastAge, releaseAge;
        int shotCount;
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
        internal float DropHeightAt(int index) => summons[index].dropHeight;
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
            potion = GetComponent<ValleyPotionUse>(); capsule = GetComponent<CapsuleCollider>();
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
            Vector3 foot = transform.position; if (capsule) foot.y = capsule.bounds.min.y;
            Ground(foot, out foot);
            // 좌우/상단 위치는 Hierarchy에서 만든 배치 프리팹의 세 기준점을 읽습니다.
            Vector3 local = formationLayout.GetChild(index).localPosition;
            Vector3 side = Vector3.Cross(Vector3.up, direction) * local.x;
            Vector3 offset = direction * local.z + side;
            float ahead = offset.magnitude; direction = offset.normalized;
            // 가까운 벽 뒤에 소환되지 않도록 출발 위치부터 검사합니다.
            foreach (var hit in Physics.SphereCastAll(foot + Vector3.up * .6f, Radius, direction, ahead,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                if (hit.transform.IsChildOf(transform) || hit.collider.GetComponentInParent<CombatHealth>()
                    || Walkover(hit.collider) || hit.normal.y > .55f) continue;
                ahead = Mathf.Min(ahead, Mathf.Max(0, hit.distance - .05f));
            }
            var point = foot + direction * ahead;
            return (Ground(point, out var floor) ? floor : foot) + Vector3.up * local.y;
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
            s.visual = Instantiate(summonPrefab, s.position, Quaternion.LookRotation(direction));
            s.visual.gameObject.SetActive(true); s.visual.Configure(tint);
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
                bool floating = formationLayout.GetChild(i).localPosition.y > .25f;
                var hover = floating ? Vector3.up * (Mathf.Sin(age * 2.2f) * .025f) : Vector3.zero;
                s.visual.transform.SetPositionAndRotation(s.position + hover,
                    Quaternion.LookRotation(direction) * Quaternion.Euler(floating ? -6 : 0, 0, 0));
                // 첫 소환은 .24초, 이후 분열은 기존 .26~1 구간에 걸쳐 모습을 갖춥니다.
                float duration = i == 0 ? .24f : SplitInterval * (1 - SplitRelease);
                s.visual.Present(Mathf.Clamp01((age - birth) / duration) * anticipation, anticipation, -1, false, floating ? 1 : 0);
                if (isNew && age - birth < .15f) GameAudio.Play("Synthesis_Material_Add", s.position, .4f, .85f + i * .13f);
            }
        }
        internal void Release(float age, int count, Vector3 direction, Vector3 point)
        {
            if (!active || released) return;
            awaiting = false; released = true; releaseAge = age; shotCount = Mathf.Clamp(count, 1, CountAt(age));
            direction = Horizontal(direction);
            for (int i = 0; i < Capacity; i++)
            {
                if (i >= shotCount)
                {
                    if (summons[i] != null && summons[i].visual) Destroy(summons[i].visual.gameObject);
                    summons[i] = null; continue;
                }
                var s = EnsureSummon(i, direction);
                s.position = FormationPoint(i, direction);
                s.dropHeight = Ground(s.position, out var floor, 2) ? Mathf.Max(0, s.position.y - floor.y) : 0;
                s.surfaceY = s.position.y - s.dropHeight;
                Vector3 aim = Vector3.ProjectOnPlane(point - s.position, Vector3.up);
                s.heading = aim.sqrMagnitude > .001f && Vector3.Dot(aim, direction) > 0 ? aim.normalized : direction;
            }
        }
        internal void SetLaunch(int index, Vector3 position, Vector3 direction, float dropHeight = 0)
        {
            summons[index].position = position; summons[index].heading = Horizontal(direction);
            summons[index].dropHeight = Mathf.Max(0, dropHeight);
            summons[index].surfaceY = position.y - summons[index].dropHeight;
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
                if (age >= fireAt && !s.launched)
                {
                    s.launched = true;
                    if (age < fireAt + .2f) { s.visual.TakeOff(s.dropHeight > .25f); GameAudio.Play("SwordAttack", s.position, .45f, .75f + i * .08f); }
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
            bool drop = s.dropHeight > .25f;
            float elapsed = Mathf.Max(0, age - fireAt);
            if (s.launched && s.finishAge < 0)
            {
                // 거리로 종료하지 않고 적/벽 충돌 또는 지면 이탈 때만 끝냅니다.
                float goal = TravelAt(elapsed, drop);
                // 한 프레임에 먼 거리를 이동해도 지형과 첫 충돌을 빠뜨리지 않습니다.
                while (s.travelled < goal - .0001f && s.finishAge < 0)
                {
                    float step = Mathf.Min(.15f, goal - s.travelled);
                    // 위에서 내려오는 강아지의 공중 높이와 바위를 넘는 지면 높이를 분리합니다.
                    var foot = new Vector3(s.position.x, s.surfaceY, s.position.z);
                    if (!TravelGround(foot, foot + s.heading * step, s.heading, out var next))
                    { if (authority) Finish(s, age, false, s.position); break; }
                    float surfaceY = next.y;
                    if (drop)
                    {
                        // 작은 이동 구간마다 포물선 높이를 계산해 벽을 뚫거나 바닥으로 순간 이동하지 않습니다.
                        float u = Mathf.Clamp01((Mathf.Sqrt(.16f + 2.4f * (s.travelled + step) / DropDistance) - .4f) / 1.2f);
                        next.y += s.dropHeight * (1 - Mathf.SmoothStep(0, 1, u));
                    }
                    if (authority && Sweep(s.position, next, s.heading, out var target, out var point, out var distance))
                    {
                        s.position = Vector3.Lerp(s.position, next, Mathf.Clamp01(distance / Mathf.Max(.0001f, Vector3.Distance(s.position, next))));
                        int previousHits = LastHitCount;
                        if (target && !target.Dead && ValleyNetworkRules.CanHit(target, this)) Strike(target, point, s.heading);
                        // 직접 맞은 적도 별도의 폭발 피해를 받습니다. 방장/솔로만 한 번 판정합니다.
                        if (Explode(point, s.heading) && LastHitCount == previousHits) ReportContact();
                        Finish(s, age, true, point); break;
                    }
                    s.position = next; s.surfaceY = surfaceY; s.travelled += step;
                }
            }
            float uDrop = drop ? Mathf.Clamp01(elapsed / DropSeconds) : 1;
            float air = drop ? 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.55f, 1, uDrop)) : 0;
            float landing = drop && elapsed >= DropSeconds ? Mathf.Sin(Mathf.Clamp01((elapsed - DropSeconds) / .18f) * Mathf.PI) : 0;
            float pitch = drop ? Mathf.Lerp(-6, 0, uDrop) + Mathf.Sin(uDrop * Mathf.PI) * 14 : 0;
            s.visual.transform.SetPositionAndRotation(s.position, Quaternion.LookRotation(s.heading) * Quaternion.Euler(pitch, 0, 0));
            if (drop && s.launched && !s.landed && uDrop >= 1 && s.finishAge < 0)
            { s.landed = true; s.visual.Land(); }
            float visualAge = anticipation + elapsed;
            float visualEnd = s.finishAge < 0 ? -1 : anticipation + Mathf.Max(0, s.finishAge - fireAt);
            s.visual.Present(visualAge, anticipation, visualEnd, s.impact, air, landing);
        }
        float TravelAt(float elapsed, bool drop)
        {
            if (!drop) return elapsed * chargeSpeed;
            float u = Mathf.Clamp01(elapsed / DropSeconds);
            float approach = DropDistance * (.4f * u + .6f * u * u);
            float run = Mathf.Max(0, elapsed - DropSeconds), blend = Mathf.Min(run, RunBlendSeconds);
            float landingSpeed = DropDistance * 1.6f / DropSeconds;
            return approach + landingSpeed * blend + (chargeSpeed - landingSpeed) * blend * blend / (2 * RunBlendSeconds)
                + chargeSpeed * Mathf.Max(0, run - RunBlendSeconds);
        }
        bool Ground(Vector3 point, out Vector3 grounded, float extraDrop = 0)
        {
            grounded = point; float nearest = float.MaxValue; bool found = false;
            foreach (var hit in Physics.RaycastAll(point + Vector3.up * .85f, Vector3.down, 2.1f + extraDrop,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                if (hit.transform.IsChildOf(transform) || hit.collider.GetComponentInParent<CombatHealth>()
                    || hit.normal.y < .45f || hit.distance >= nearest) continue;
                nearest = hit.distance; grounded = hit.point; found = true;
            }
            return found;
        }
        static bool Walkover(Collider collider)
        {
            var surface = collider.GetComponentInParent<ValleySummonWalkoverSurface>();
            return surface && surface.isActiveAndEnabled;
        }
        bool TravelGround(Vector3 from, Vector3 to, Vector3 heading, out Vector3 grounded)
        {
            // 앞쪽 바위 윗면을 미리 읽어 올라가고, 지나간 뒤에는 부드럽게 지면으로 내려옵니다.
            bool found = Ground(to, out var floor, WalkoverHeight);
            float height = found ? floor.y : float.NegativeInfinity;
            float underfoot = height;
            for (int i = 0; i <= 3; i++)
            {
                var probe = to + heading * (WalkoverLookAhead * i / 3f);
                int count = Physics.RaycastNonAlloc(probe + Vector3.up * WalkoverHeight, Vector3.down,
                    walkoverHits, WalkoverHeight * 2, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                var hits = count == walkoverHits.Length
                    ? Physics.RaycastAll(probe + Vector3.up * WalkoverHeight, Vector3.down, WalkoverHeight * 2,
                        Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) : walkoverHits;
                if (hits != walkoverHits) count = hits.Length;
                for (int j = 0; j < count; j++)
                {
                    var hit = hits[j];
                    if (hit.normal.y < .35f || !Walkover(hit.collider)) continue;
                    height = Mathf.Max(height, hit.point.y + .035f); found = true;
                    if (i == 0) underfoot = Mathf.Max(underfoot, hit.point.y + .035f);
                }
            }
            grounded = to;
            if (!found) return false;
            float step = Vector3.Distance(from, to);
            grounded.y = Mathf.Max(underfoot, Mathf.MoveTowards(from.y, height, step * (height > from.y ? 3.8f : 2.4f)));
            return true;
        }
        bool Sweep(Vector3 from, Vector3 to, Vector3 heading, out CombatHealth target, out Vector3 point, out float distance)
        {
            var start = from + Vector3.up * .64f + heading * .5f;
            var delta = to - from; float length = delta.magnitude;
            target = null; point = start; distance = float.PositiveInfinity;
            // 이미 머리와 겹친 상대도 첫 프레임에 처리합니다.
            foreach (var c in Physics.OverlapSphere(start, Radius, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide))
            {
                if (!Candidate(c, out var hp)) continue;
                if (!hp && c.ClosestPoint(start).y < start.y - Radius * .8f) continue;
                target = hp; point = c.ClosestPoint(start); distance = 0; return true;
            }
            if (length <= .00001f) return false;
            foreach (var hit in Physics.SphereCastAll(start, Radius, delta / length, length,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide))
            {
                if (hit.distance >= distance || !Candidate(hit.collider, out var hp) || (!hp && hit.normal.y > .55f)) continue;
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
