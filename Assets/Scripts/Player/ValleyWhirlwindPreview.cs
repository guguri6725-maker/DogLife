using UnityEngine;

namespace DogLife
{
    // 로비에서 장착한 휠윈드입니다. Hierarchy의 연출을 재생하고 멀티 피해는 방장만 확정합니다.
    [DisallowMultipleComponent, DefaultExecutionOrder(330)]
    public sealed partial class ValleyWhirlwindPreview : MonoBehaviour
    {
        public ValleyCastAnimationPreview castPreview;
        public PlayerSpiritVisual spirit;
        public PlayerInventory inventory;
        public ValleySplitBlades splitBlades;
        public Transform sword;
        public LineRenderer outerTrail, innerTrail;
        public LineRenderer bladeSweep;
        public Renderer launchGlint;
        public bool playOnce;
        [Min(0)] public float cooldown = 12;
        [Min(.5f)] public float spinDuration = 3f;
        [Range(180, 1080)] public float degreesPerSecond = 600;
        [Min(.6f)] public float gripRadius = .88f;
        [Range(.4f, 1.2f)] public float orbitHeight = .72f;
        [Range(.1f, .6f)] public float drawBack = .34f;
        [Range(.05f, .5f)] public float accelerationTime = .22f, returnTime = .28f;
        public Vector3 gripLocal = new Vector3(0, .12f, 0);
        public Vector3 tipLocal = new Vector3(.07f, 1, 0);
        public Vector3 centreLocal = new Vector3(0, .5f, 0);
        public Vector3 restingMeshEuler;

        const int TrailPoints = 65;
        readonly Vector3[] outerPoints = new Vector3[TrailPoints];
        readonly Vector3[] innerPoints = new Vector3[TrailPoints];
        readonly Vector3[] sweepPoints = new Vector3[TrailPoints];
        MaterialPropertyBlock glintProperties;
        static readonly int StrengthId = Shader.PropertyToID("_Strength");
        Vector3 authoredScale, heading;
        Quaternion bladeAlignment;
        float elapsed, castDuration;
        bool playing;
        ValleyNetworkActor actor;
        bool awaitingStart;
        float requestedAt;
        float nextReady;

        // 솔로는 로컬 시간, 멀티는 방장이 승인한 재사용 타이머를 표시합니다.
        public float CooldownRemaining => ValleyNetworkRules.Active
            ? actor && actor.Ready ? actor.WhirlwindCooldownRemaining : 0 : Mathf.Max(0, nextReady - Time.time);

        public bool IsPlaying => playing || awaitingStart;
        internal float Duration => (castPreview && castPreview.bodyAnimation
            ? castPreview.bodyAnimation.CastAnticipationDuration : .48f) + spinDuration + returnTime;
        internal int EquippedSlot => splitBlades ? splitBlades.EquippedSkills.SlotOf(ValleyActiveSkill.Whirlwind) : -1;
        public float Elapsed => elapsed;
        public Vector3 OrbitCentre => spirit
            ? new Vector3(spirit.SwordCentre.x, spirit.SwordFloor + orbitHeight, spirit.SwordCentre.z) : transform.position;
        public Vector3 BladeGrip => sword ? sword.TransformPoint(gripLocal) : Vector3.zero;
        public Vector3 BladeTip => sword ? sword.TransformPoint(tipLocal) : Vector3.zero;
        public string Phase => !playing ? "Idle" : elapsed < castDuration * .75f ? "Windup"
            : elapsed < castDuration + spinDuration ? "Orbit" : "Return";

        void Awake()
        {
            actor = GetComponentInParent<ValleyNetworkActor>();
            if (sword) authoredScale = sword.localScale;
            glintProperties = new MaterialPropertyBlock();
            // 실제 메시의 손잡이→칼끝 축을 사용해 휘어진 검도 항상 바깥을 향합니다.
            bladeAlignment = Quaternion.FromToRotation((tipLocal - gripLocal).normalized, Vector3.up);
        }

        internal bool HandleInput()
        {
            if (!isActiveAndEnabled) return false;
            if (ValleyActiveSkills.Pressed(EquippedSlot))
            {
                if (!IsPlaying) TryPlay();
                return true;
            }
            return IsPlaying;
        }

        bool HasSword => inventory && inventory.EquippedWeapon
            && inventory.EquippedWeapon.weaponCategory == InventoryWeapon.WeaponCategory.Sword;

        public bool TryPlay()
        {
            if (IsPlaying || !CanBegin() || !castPreview.CanStartSkill()) return false;
            if (ValleyNetworkRules.Active)
            {
                if (!actor || !actor.Ready || !actor.IsLocal || actor.ReturningToLobby) return false;
                // 승인 전 피해나 시전을 만들지 않고, 승인된 시작 틱을 모든 화면이 공유합니다.
                awaitingStart = true;
                requestedAt = Time.unscaledTime;
                actor.StartWhirlwind(EquippedSlot);
                return true;
            }
            if (!Begin(0, spirit.RestingSwordFacing)) return false;
            nextReady = Time.time + cooldown;
            return true;
        }

        internal bool CanBegin() => !playing && CooldownRemaining <= 0 && EquippedSlot >= 0 && isActiveAndEnabled && castPreview
            && castPreview.CanStartState() && spirit && spirit.isActiveAndEnabled && sword && HasSword
            && gameObject.scene.name != "ValleyLobby" && (!splitBlades || !splitBlades.OwnsSwordVisual)
            && (!castPreview.potionUse || !castPreview.potionUse.IsHolding);

        internal bool CanContinue => castPreview && castPreview.health && !castPreview.health.Dead && HasSword
            && spirit && spirit.isActiveAndEnabled && inventory.EquippedWeapon == castWeapon
            && (!castPreview.potionUse || !castPreview.potionUse.IsHolding)
            && (!castPreview.combat || !castPreview.combat.IsAttacking);

        internal bool Begin(float age, Vector3 direction)
        {
            if (!castPreview || !castPreview.bodyAnimation || !spirit || !sword || !HasSword || age >= Duration) return false;
            heading = Vector3.ProjectOnPlane(direction, Vector3.up).normalized;
            if (heading.sqrMagnitude < .01f) heading = Vector3.forward;
            castDuration = castPreview.bodyAnimation.CastAnticipationDuration;
            elapsed = Mathf.Max(0, age);
            awaitingStart = false;
            playing = true;
            // 정지할 때만 몸 예고 자세를 쓰고, 이동·대시는 그대로 유지합니다.
            castPreview.PlayAnticipation(elapsed);
            BeginDamage();
            sword.gameObject.SetActive(true);
            spirit.StowSword();
            Pose();
            return true;
        }

        void Update()
        {
            if (awaitingStart && Time.unscaledTime - requestedAt > 2f) awaitingStart = false;
            if (!playOnce) return;
            playOnce = false;
            TryPlay();
        }

        void LateUpdate()
        {
            if (ValleyNetworkRules.Active)
            {
                if (!actor || !actor.Ready) { Stop(); return; }
                actor.SyncWhirlwind(this);
            }
            if (!playing) return;
            if (!CanContinue)
            { Stop(); return; }
            // 회전 중심은 현재 몸 위치를 사용하므로 이동·점프·대시에도 끊기거나 늘어지지 않습니다.
            float previousElapsed = elapsed;
            elapsed = ValleyNetworkRules.Active && actor.HasStateAuthority
                ? Mathf.Max(elapsed, actor.WhirlwindElapsed) : elapsed + Time.deltaTime;
            // 낮은 프레임에서도 마지막 회전 구간을 먼저 처리하고 복귀/종료에는 피해를 주지 않습니다.
            UpdateDamage(previousElapsed);
            if (elapsed >= castDuration + spinDuration + returnTime) { Stop(); return; }
            Pose();
        }

        Vector3 Radial(float angle) => Quaternion.AngleAxis(angle, Vector3.up) * heading;
        Quaternion OutwardRotation(Vector3 radial) => Quaternion.LookRotation(Vector3.up, radial) * bladeAlignment;
        float SweepAngle(float age)
        {
            float ramp = Mathf.Max(.01f, accelerationTime);
            float u = Mathf.Clamp01(age / ramp);
            // SmoothStep 속도를 적분해서 가속이 끝나는 지점에서도 각도가 튀지 않습니다.
            float cruise = degreesPerSecond * (ramp * (u * u * u - .5f * u * u * u * u) + Mathf.Max(0, age - ramp));
            // 첫 바퀴는 모은 힘을 빠르게 풀고, 이후에는 작은 속도 변화로 무게감을 남깁니다.
            float release = 42f * Ease((age - .015f) / .24f);
            float rhythm = 3f * Mathf.Sin(age * degreesPerSecond * Mathf.Deg2Rad) * Ease(age / ramp);
            return cruise + release + rhythm;
        }
        static float Ease(float t) => Mathf.SmoothStep(0, 1, Mathf.Clamp01(t));
        Vector3 Scaled(Vector3 local) => Vector3.Scale(authoredScale, local);

        void PlaceCentre(Vector3 centre, Quaternion rotation)
        {
            sword.SetPositionAndRotation(centre - rotation * Scaled(centreLocal), rotation);
        }

        void Pose()
        {
            float launch = castDuration * .75f;
            float finish = castDuration + spinDuration;
            Vector3 centre = OrbitCentre;
            Vector3 right = Vector3.Cross(Vector3.up, heading);
            Vector3 rest = SpiritFlyingSword.RestCentre(spirit, heading);
            Quaternion restRotation = SpiritFlyingSword.RestPose(heading) * Quaternion.Euler(restingMeshEuler);
            if (elapsed < launch)
            {
                float pull = Ease(elapsed / (castDuration * .31f));
                float settle = Ease((elapsed - castDuration * .31f) / (castDuration * .27f));
                Vector3 drawn = rest - heading * (drawBack * pull) + right * (.045f * pull);
                Vector3 radial = Radial(120);
                Quaternion ready = OutwardRotation(radial);
                Vector3 readyCentre = centre + radial * gripRadius + ready * Scaled(centreLocal - gripLocal);
                PlaceCentre(Vector3.Lerp(drawn, readyCentre, settle), Quaternion.Slerp(restRotation, ready, settle));
                HideTrails();
                // 자세를 잡은 마지막 순간에 작은 빛을 모으고 출발 직전 잠깐 멈춥니다.
                DrawGlint(BladeGrip, Ease((elapsed / castDuration - .48f) / .27f) * .35f, .35f);
                return;
            }
            float spinAge = Mathf.Min(elapsed, finish) - launch;
            float angle = 120 + SweepAngle(spinAge);
            Vector3 outward = Radial(angle);
            Quaternion rotation = OutwardRotation(outward);
            Vector3 grip = centre + outward * gripRadius;
            Vector3 swordCentre = grip + rotation * Scaled(centreLocal - gripLocal);
            if (elapsed <= finish) PlaceCentre(swordCentre, rotation);
            else
            {
                // 복귀할 때도 몸을 가로지르지 않고 바깥 원호를 따라 대기 위치로 돌아갑니다.
                float u = Ease((elapsed - finish) / Mathf.Max(.05f, returnTime));
                Vector3 homeHeading = Vector3.ProjectOnPlane(spirit.RestingSwordFacing, Vector3.up).normalized;
                if (homeHeading.sqrMagnitude < .01f) homeHeading = heading;
                Vector3 home = SpiritFlyingSword.RestCentre(spirit, homeHeading);
                Vector3 a = swordCentre - centre, b = home - centre;
                Vector3 flatA = Vector3.ProjectOnPlane(a, Vector3.up), flatB = Vector3.ProjectOnPlane(b, Vector3.up);
                float turn = Vector3.SignedAngle(flatA, flatB, Vector3.up);
                Vector3 travel = Quaternion.AngleAxis(turn * u, Vector3.up) * flatA.normalized
                    * Mathf.Lerp(flatA.magnitude, flatB.magnitude, u);
                travel.y = Mathf.Lerp(a.y, b.y, u);
                PlaceCentre(centre + travel, Quaternion.Slerp(rotation,
                    SpiritFlyingSword.RestPose(homeHeading) * Quaternion.Euler(restingMeshEuler), u));
            }
            DrawTrails(centre, spinAge, Mathf.Clamp01((finish + returnTime * .6f - elapsed) / (returnTime * .6f)));
            float flash = Mathf.Clamp01(1f - spinAge / .23f);
            DrawGlint(BladeGrip, flash * flash, Mathf.Lerp(.9f, .35f, 1f - flash));
        }

        void DrawTrails(Vector3 centre, float age, float fade)
        {
            float head = 120 + SweepAngle(age);
            float tailAge = Mathf.Max(0, age - .22f);
            float tail = Mathf.Max(head - 145, 120 + SweepAngle(tailAge));
            float length = Scaled(tipLocal - gripLocal).magnitude;
            float strength = Ease(age / accelerationTime) * fade;
            for (int i = 0; i < TrailPoints; i++)
            {
                float t = i / (float)(TrailPoints - 1);
                Vector3 radial = Radial(Mathf.Lerp(head, tail, t));
                outerPoints[i] = centre + radial * (gripRadius + length * .97f);
                // 면 잔상은 칼날 안쪽에만 두고, 서로 다른 길이의 선으로 회전 방향을 보여줍니다.
                innerPoints[i] = centre + Radial(Mathf.Lerp(head, Mathf.Lerp(head, tail, .76f), t))
                    * (gripRadius + length * .69f);
                sweepPoints[i] = centre + radial * (gripRadius + length * .80f);
            }
            DrawTrail(outerTrail, outerPoints, strength);
            DrawTrail(innerTrail, innerPoints, strength * .7f);
            DrawTrail(bladeSweep, sweepPoints, strength);
        }

        static void DrawTrail(LineRenderer line, Vector3[] points, float strength)
        {
            if (!line) return;
            line.enabled = strength > .001f;
            line.widthMultiplier = strength;
            line.positionCount = points.Length;
            line.SetPositions(points);
        }
        void DrawGlint(Vector3 position, float strength, float size)
        {
            if (!launchGlint) return;
            launchGlint.enabled = strength > .001f;
            if (!launchGlint.enabled) return;
            // Hierarchy의 섬광 메시를 카메라 쪽으로 돌립니다. 빛은 짧게만 보여 시야를 가리지 않습니다.
            var camera = Camera.main;
            launchGlint.transform.position = position;
            if (camera) launchGlint.transform.rotation = camera.transform.rotation;
            launchGlint.transform.localScale = Vector3.one * size;
            if (glintProperties == null) glintProperties = new MaterialPropertyBlock();
            glintProperties.SetFloat(StrengthId, strength);
            launchGlint.SetPropertyBlock(glintProperties);
        }
        void HideTrails()
        {
            if (outerTrail) outerTrail.enabled = false;
            if (innerTrail) innerTrail.enabled = false;
            if (bladeSweep) bladeSweep.enabled = false;
        }
        public void Stop()
        {
            awaitingStart = false;
            playing = false;
            EndDamage();
            if (sword) sword.gameObject.SetActive(false);
            HideTrails();
            if (launchGlint) launchGlint.enabled = false;
        }
        void OnEnable() { Stop(); }
        void OnDisable() { Stop(); }
    }
}
