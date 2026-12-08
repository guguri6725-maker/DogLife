using UnityEngine;

namespace DogLife
{
    // Hierarchy에서 만든 모델·날 끝·잔상·먼지를 같은 도끼 궤적으로 움직입니다.
    public sealed class ValleyFloatingAxe : MonoBehaviour
    {
        public const int ComboCount = 2;
        public Transform model, bladeHead, edgeA, edgeMiddle, edgeB;
        public Transform bladeBackUpper, bladeBackLower;
        public LineRenderer trail;
        public ParticleSystem dust;
        public ValleyAxeImpact impactPrefab;
        public Vector2 windups = new Vector2(.64f, .80f);
        public Vector2 cuts = new Vector2(.32f, .30f);
        public Vector2 recoveries = new Vector2(.24f, .56f);
        public Vector2 damageMultipliers = new Vector2(1, 1.5f);
        [Tooltip("도끼 머리의 실제 두께와 약 15~18cm의 명중 여유를 포함합니다.")]
        [Min(.01f)] public float edgeRadius = .42f;
        public float forwardOffset = .65f, sideOffset = .22f;
        [Min(.1f)] public float swingRadius = 1.95f, swingHeight = 2.35f;
        PlayerSpiritVisual owner;
        PlayerWeapons weapons;
        InventoryWeapon weapon;
        ValleySwordEnhancement enhancement;
        Vector3 headLocal, edgeLocalA, edgeLocalMiddle, edgeLocalB, startOffset, heading, lastCentre;
        Vector3 backUpperLocal, backLowerLocal;
        Quaternion startRotation;
        int stage = -1;
        int enhancementBursts;
        float age, previousCut, releaseAt, groundRise, carryStartAngle;
        const float ChopStart = -46, ChopEnd = 105;
        const float ChopTrailWidth = 1.36f, ChopHitPadding = .12f;
        bool releasing, groundedImpact, shown;
        readonly Vector3[] trailPoints = new Vector3[28];

        public bool Attacking => stage >= 0;
        internal bool SkillControlled { get; private set; }
        public float Windup(int index) => windups[Mathf.Clamp(index, 0, ComboCount - 1)];
        public float Duration(int index) => Windup(index) + cuts[index] + recoveries[index];
        public Vector3 BladeCentre => bladeHead.position;

        void Awake()
        {
            headLocal = model.InverseTransformPoint(bladeHead.position);
            edgeLocalA = model.InverseTransformPoint(edgeA.position);
            edgeLocalMiddle = edgeMiddle ? model.InverseTransformPoint(edgeMiddle.position) : (edgeLocalA + model.InverseTransformPoint(edgeB.position)) * .5f;
            edgeLocalB = model.InverseTransformPoint(edgeB.position);
            backUpperLocal = bladeBackUpper ? model.InverseTransformPoint(bladeBackUpper.position) : headLocal;
            backLowerLocal = bladeBackLower ? model.InverseTransformPoint(bladeBackLower.position) : headLocal;
        }

        public void ShowEquipped(PlayerSpiritVisual spirit, InventoryWeapon item)
        {
            owner = spirit; weapon = item;
            if (!enhancement) enhancement = spirit.GetComponent<ValleySwordEnhancement>();
            if (shown && gameObject.activeSelf && model.gameObject.activeSelf) return;
            shown = true;
            gameObject.SetActive(true); model.gameObject.SetActive(true);
            stage = -1; releasing = false;
            Rest(out var point, out var rotation);
            Place(point, rotation);
            if (trail) trail.enabled = false;
        }

        public void Begin(int index, Vector3 facing, PlayerWeapons source, InventoryWeapon item)
        {
            weapons = source; weapon = item;
            startOffset = bladeHead.position - owner.SwordCentre;
            startRotation = model.rotation;
            stage = index; age = previousCut = 0;
            enhancementBursts = 0;
            heading = facing.normalized; lastCentre = owner.SwordCentre;
            // 내리막·공중에서는 몸 높이를 따르고, 앞쪽 오르막만 보정해 날이 깊이 묻히지 않게 합니다.
            var forward = FlatForward();
            var right = Vector3.Cross(Vector3.up, forward);
            var probe = owner.SwordCentre + forward * (forwardOffset + swingRadius * .966f - .13f) + right * sideOffset;
            var motor = owner.GetComponent<PlayerMotor>();
            groundRise = Physics.Raycast(probe + Vector3.up * 2, Vector3.down, out var floor, 5,
                motor.groundMask, QueryTriggerInteraction.Ignore)
                ? Mathf.Clamp(floor.point.y - owner.SwordFloor + .07f, 0, .6f) : 0;
            // 1타 끝의 접선 방향으로 감아 올립니다. 추가 한 바퀴는 만들지 않습니다.
            var carryStart = startOffset - forward * .5f;
            carryStartAngle = Mathf.Atan2(Vector3.Dot(carryStart, right), Vector3.Dot(carryStart, forward));
            releasing = groundedImpact = false;
            if (trail) trail.enabled = false;
            Draw();
        }

        public void Tick(float elapsed, Vector3 facing)
        {
            if (!Attacking || !owner) return;
            float windup = Windup(stage);
            if (age < windup) heading = facing.normalized;
            age = Mathf.Max(age, elapsed);
            float u = Mathf.Clamp01((age - windup) / cuts[stage]);
            // 낮은 프레임에서도 칼날이 이동한 구간 전체를 촘촘히 검사합니다.
            if (u > previousCut && weapons && weapon)
            {
                int samples = Mathf.Clamp(Mathf.CeilToInt((u - previousCut) * 32), 1, 32);
                Cut(previousCut, lastCentre, out var lastPoint, out var lastRotation);
                var a = Edge(lastPoint, lastRotation, edgeLocalA);
                var m = Edge(lastPoint, lastRotation, edgeLocalMiddle);
                var b = Edge(lastPoint, lastRotation, edgeLocalB);
                var upper = Edge(lastPoint, lastRotation, backUpperLocal);
                var lower = Edge(lastPoint, lastRotation, backLowerLocal);
                for (int i = 1; i <= samples; i++)
                {
                    float v = i / (float)samples;
                    var centre = Vector3.Lerp(lastCentre, owner.SwordCentre, v);
                    Cut(Mathf.Lerp(previousCut, u, v), centre, out var point, out var rotation);
                    var nextA = Edge(point, rotation, edgeLocalA);
                    var nextM = Edge(point, rotation, edgeLocalMiddle);
                    var nextB = Edge(point, rotation, edgeLocalB);
                    var nextUpper = Edge(point, rotation, backUpperLocal);
                    var nextLower = Edge(point, rotation, backLowerLocal);
                    float power = damageMultipliers[stage];
                    weapons.ApplySweptMelee(weapon, centre, a, nextA, edgeRadius, power);
                    weapons.ApplySweptMelee(weapon, centre, m, nextM, edgeRadius, power);
                    weapons.ApplySweptMelee(weapon, centre, b, nextB, edgeRadius, power);
                    // 도끼의 둥근 날 중앙도 검사해, 날에 닿았는데 빠지는 구간을 없앱니다.
                    weapons.ApplySweptMelee(weapon, centre, nextA, nextM, edgeRadius, power);
                    weapons.ApplySweptMelee(weapon, centre, nextM, nextB, edgeRadius, power);
                    // 날 끝뿐 아니라 넓은 도끼 머리의 안쪽·뒷면도 보이는 궤적에 맞춰 검사합니다.
                    weapons.ApplySweptMelee(weapon, centre, upper, nextUpper, edgeRadius, power);
                    weapons.ApplySweptMelee(weapon, centre, lower, nextLower, edgeRadius, power);
                    weapons.ApplySweptMelee(weapon, centre, nextB, nextUpper, edgeRadius, power);
                    weapons.ApplySweptMelee(weapon, centre, nextUpper, nextLower, edgeRadius, power);
                    weapons.ApplySweptMelee(weapon, centre, nextLower, nextA, edgeRadius, power);
                    weapons.ApplySweptMelee(weapon, centre, nextM, nextUpper, edgeRadius, power);
                    weapons.ApplySweptMelee(weapon, centre, nextM, nextLower, edgeRadius, power);
                    // 2타의 주 잔상도 실제 공격 폭입니다. 같은 중심 궤적에 반폭과 작은 명중 여유를 더합니다.
                    if (stage == 1)
                        weapons.ApplySweptMelee(weapon, centre, lastPoint, point,
                            Mathf.Max(edgeRadius, ChopTrailWidth * .5f + ChopHitPadding), power);
                    lastPoint = point;
                    a = nextA; m = nextM; b = nextB;
                    upper = nextUpper; lower = nextLower;
                }
            }
            previousCut = u; lastCentre = owner.SwordCentre;
            Draw();
            if (u >= 1 && !groundedImpact)
            {
                groundedImpact = true;
                if (stage == 1) GroundImpact();
            }
        }

        Vector3 Edge(Vector3 head, Quaternion rotation, Vector3 local)
            => head + rotation * Vector3.Scale(model.lossyScale, local - headLocal);

        Vector3 FlatForward()
        {
            var forward = Vector3.ProjectOnPlane(heading, Vector3.up).normalized;
            return forward.sqrMagnitude < .01f ? Vector3.forward : forward;
        }

        static Quaternion BladeRotation(Vector3 handle, Vector3 travel)
        {
            // 모델의 -X가 실제 칼날입니다. 날을 속도 방향에 맞추고 넓은 면으로 찍지 않게 합니다.
            return Quaternion.LookRotation(Vector3.Cross(handle, travel).normalized, handle);
        }

        void Orbit(float angle, Vector3 centre, out Vector3 head, out Quaternion rotation)
        {
            var forward = FlatForward();
            var right = Vector3.Cross(Vector3.up, forward);
            float a = angle * Mathf.Deg2Rad;
            var radial = Vector3.up * Mathf.Cos(a) + forward * Mathf.Sin(a);
            float floor = centre.y - (owner.SwordCentre.y - owner.SwordFloor);
            // 손목만 움직이지 않고 몸 위·앞을 크게 감싸는 거대 도끼의 원호를 만듭니다.
            // 손잡이를 내리며 찍어, 마지막에 도끼가 뒤집혀 몸 쪽으로 되감기지 않게 합니다.
            float lower = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(ChopStart, ChopEnd, angle));
            var pivot = new Vector3(centre.x, floor + Mathf.Lerp(swingHeight, 1f, lower) + groundRise, centre.z)
                + forward * forwardOffset + right * sideOffset;
            head = pivot + radial * swingRadius;
            var tangent = -Vector3.up * Mathf.Sin(a) + forward * Mathf.Cos(a);
            rotation = BladeRotation(radial, tangent);
        }

        void Cut(float u, Vector3 centre, out Vector3 head, out Quaternion rotation)
        {
            if (stage == 0)
            {
                // 참고 영상의 1타: 오른쪽 어깨 뒤에서 정면을 넓게 쓸어 왼쪽 아래까지 보냅니다.
                float t = u * u * u * (3.65f - 2.65f * u);
                var forward = FlatForward();
                var right = Vector3.Cross(Vector3.up, forward);
                float a = Mathf.Lerp(112, -108, t) * Mathf.Deg2Rad;
                float floor = centre.y - (owner.SwordCentre.y - owner.SwordFloor);
                var radial = right * Mathf.Sin(a) + forward * Mathf.Cos(a);
                head = new Vector3(centre.x, floor + Mathf.Lerp(2.05f, .85f, t) + groundRise, centre.z)
                    + forward * .5f + radial * (swingRadius * 1.18f);
                var grip = new Vector3(centre.x, floor + 1.05f, centre.z) + forward * .35f;
                var handle = (head - grip).normalized;
                var tangent = (-right * Mathf.Cos(a) + forward * Mathf.Sin(a) - Vector3.up * .16f).normalized;
                rotation = BladeRotation(handle, tangent);
                return;
            }
            // 2타는 머리 뒤로 감아 올린 도끼를 가속해 내려찍습니다.
            float chop = u * u * u;
            Orbit(Mathf.Lerp(ChopStart, ChopEnd, chop), centre, out head, out rotation);
        }

        void CarryWindup(float t, out Vector3 head, out Quaternion rotation)
        {
            Orbit(ChopStart, owner.SwordCentre, out head, out rotation);
            var forward = FlatForward();
            var right = Vector3.Cross(Vector3.up, forward);
            var tangent = -right * Mathf.Cos(carryStartAngle) + forward * Mathf.Sin(carryStartAngle);
            var start = owner.SwordCentre + startOffset;
            // 시작 속도는 남기고 머리 뒤에서만 감속해, 1타의 관성을 짧은 곡선으로 이어받습니다.
            float enter = t + t * t - t * t * t;
            head = Bezier(start, start + tangent * 1.65f + Vector3.up * .30f,
                head - forward * 1.05f - right * .65f + Vector3.up * .16f, head, enter);
            rotation = Quaternion.Slerp(startRotation, rotation, enter);
        }

        static Vector3 Bezier(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float t)
        {
            float s = 1 - t;
            return s * s * s * a + 3 * s * s * t * b + 3 * s * t * t * c + t * t * t * d;
        }

        void Pose(float time, out Vector3 head, out Quaternion rotation)
        {
            float windup = Windup(stage);
            if (time >= windup + cuts[stage])
            {
                // 내려찍은 날은 잠시 바닥에 남긴 뒤 천천히 빼내 무거운 무기의 저항을 표현합니다.
                float hold = stage == 1 ? .16f : .06f;
                float recovery = Mathf.Clamp01((time - windup - cuts[stage] - hold) / Mathf.Max(.01f, recoveries[stage] - hold));
                float settle = Mathf.SmoothStep(0, 1, recovery);
                if (stage == 0)
                {
                    Cut(1, owner.SwordCentre, out head, out rotation);
                    head += Vector3.up * (settle * .10f);
                }
                else Orbit(Mathf.Lerp(ChopEnd, ChopEnd - 6, settle), owner.SwordCentre, out head, out rotation);
                return;
            }
            if (time >= windup) { Cut(Mathf.Clamp01((time - windup) / cuts[stage]), owner.SwordCentre, out head, out rotation); return; }
            float t = Mathf.Clamp01(time / windup);
            if (stage == 1) { CarryWindup(t, out head, out rotation); return; }
            Cut(0, owner.SwordCentre, out head, out rotation);
            var forward = FlatForward();
            var right = Vector3.Cross(Vector3.up, forward);
            var start = owner.SwordCentre + startOffset;
            float enter = Mathf.SmoothStep(0, 1, t);
            head = Bezier(start, start + right * .35f - forward * .45f,
                head - forward * .45f + Vector3.up * .18f, head, enter);
            rotation = Quaternion.Slerp(startRotation, rotation, enter);
        }

        void Rest(out Vector3 head, out Quaternion rotation)
        {
            var forward = Vector3.ProjectOnPlane(owner.RestingSwordFacing, Vector3.up).normalized;
            if (forward.sqrMagnitude < .01f) forward = owner.SwordFacing;
            var right = Vector3.Cross(Vector3.up, forward);
            head = owner.SwordCentre + right * 1.60f
                + forward * .65f + Vector3.up * 1.35f;
            // 실제 날(-X)은 정면, 손잡이는 살짝 바깥으로 기울여 대기합니다.
            rotation = BladeRotation((Vector3.up + right * .10f).normalized, forward);
        }

        void Place(Vector3 head, Quaternion rotation)
        { model.SetPositionAndRotation(head - rotation * Vector3.Scale(model.lossyScale, headLocal), rotation); }

        internal bool BeginSkillPose()
        {
            if (!owner || !model || !model.gameObject.activeInHierarchy) return false;
            stage = -1; releasing = false; SkillControlled = true;
            if (trail) trail.enabled = false;
            return true;
        }
        internal void PoseSkill(Vector3 head, Quaternion rotation)
        { if (SkillControlled) Place(head, rotation); }
        // 포획할 때 머리 중심 대신 실제 날 중간을 상대의 접촉점에 고정합니다.
        internal Vector3 SkillEdgeOffset(Quaternion rotation)
            => rotation * Vector3.Scale(model.lossyScale, edgeLocalMiddle - headLocal);
        internal void SweepHeavy(PlayerWeapons source, InventoryWeapon item, Vector3 origin,
            Vector3 from, Quaternion fromRotation, Vector3 to, Quaternion rotation, float power)
        {
            // 강공격도 모델의 날·뒷면까지 검사하여 기본공격과 같은 명중 여유를 유지합니다.
            var a = Edge(to, rotation, edgeLocalA);
            var b = Edge(to, rotation, edgeLocalB);
            var m = Edge(to, rotation, edgeLocalMiddle);
            var upper = Edge(to, rotation, backUpperLocal);
            var lower = Edge(to, rotation, backLowerLocal);
            source.ApplySweptMelee(item, origin, Edge(from, fromRotation, edgeLocalA), a, edgeRadius, power);
            source.ApplySweptMelee(item, origin, Edge(from, fromRotation, edgeLocalB), b, edgeRadius, power);
            source.ApplySweptMelee(item, origin, Edge(from, fromRotation, edgeLocalMiddle), m, edgeRadius, power);
            source.ApplySweptMelee(item, origin, a, m, edgeRadius, power);
            source.ApplySweptMelee(item, origin, m, b, edgeRadius, power);
            source.ApplySweptMelee(item, origin, b, upper, edgeRadius, power);
            source.ApplySweptMelee(item, origin, upper, lower, edgeRadius, power);
            source.ApplySweptMelee(item, origin, lower, a, edgeRadius, power);
            source.ApplySweptMelee(item, origin, Edge(from, fromRotation, backUpperLocal), upper, edgeRadius, power);
            source.ApplySweptMelee(item, origin, Edge(from, fromRotation, backLowerLocal), lower, edgeRadius, power);
        }
        internal void EndSkillPose()
        {
            if (!SkillControlled) return;
            SkillControlled = false;
            startOffset = bladeHead.position - owner.SwordCentre; startRotation = model.rotation;
            stage = -1; releasing = true; releaseAt = Time.time;
        }

        public void Draw()
        {
            if (!owner || !model.gameObject.activeSelf || SkillControlled) return;
            if (!Attacking)
            {
                Rest(out var head, out var rotation);
                if (releasing)
                {
                    float t = Mathf.SmoothStep(0, 1, (Time.time - releaseAt) / .36f);
                    head = Vector3.Lerp(owner.SwordCentre + startOffset, head, t);
                    rotation = Quaternion.Slerp(startRotation, rotation, t);
                    if (t >= 1) releasing = false;
                }
                Place(head, rotation);
                if (trail) trail.enabled = false;
                return;
            }
            Pose(age, out var point, out var turn);
            Place(point, turn);
            DrawTrail();
            DrawEnhancedSweep();
        }

        void DrawEnhancedSweep()
        {
            float u = Mathf.Clamp01((age - Windup(stage)) / cuts[stage]);
            int count = stage == 1 ? 6 : 5;
            // 프레임마다 중복 생성하지 않고, 날이 지나간 지점마다 한 번씩만 터뜨립니다.
            while (enhancementBursts < count)
            {
                float sample = Mathf.Lerp(.12f, .94f, enhancementBursts / (float)(count - 1));
                if (u < sample) break;
                if (enhancement && enhancement.VisualStrength > 0)
                {
                    Cut(sample, owner.SwordCentre, out var head, out var rotation);
                    ValleyAxeImpact.Sweep(impactPrefab, Edge(head, rotation, edgeLocalMiddle), FlatForward(), stage == 1);
                }
                enhancementBursts++;
            }
        }

        void DrawTrail()
        {
            if (!trail) return;
            float windup = Windup(stage), end = windup + cuts[stage];
            bool carrying = stage == 1 && age > windup * .02f && age < windup;
            float strength = carrying ? .32f : Mathf.Clamp01((age - windup) / .04f)
                * Mathf.Clamp01(1 - (age - end) / .20f);
            trail.enabled = strength > .001f;
            if (!trail.enabled) return;
            float headAge = Mathf.Min(age, end);
            float tailAge = Mathf.Max(carrying ? 0 : windup, headAge - (carrying ? .13f : .18f));
            for (int i = 0; i < trailPoints.Length; i++)
            {
                Pose(Mathf.Lerp(headAge, tailAge, i / (float)(trailPoints.Length - 1)), out var p, out _);
                trailPoints[i] = p;
            }
            trail.positionCount = trailPoints.Length; trail.SetPositions(trailPoints);
            trail.widthMultiplier = strength * (stage == 1 ? ChopTrailWidth : 1.02f);
        }

        void GroundImpact()
        {
            var motor = owner.GetComponent<PlayerMotor>();
            Cut(1, owner.SwordCentre, out var end, out var rotation);
            var contact = Edge(end, rotation, edgeLocalMiddle);
            if (!Physics.Raycast(contact + Vector3.up * .45f, Vector3.down, out var hit,
                1.05f, motor.groundMask, QueryTriggerInteraction.Ignore)) return;
            if (impactPrefab)
            {
                Instantiate(impactPrefab, hit.point, Quaternion.identity).Burst(FlatForward(), true, true,
                    enhancement && enhancement.VisualStrength > 0);
                GameAudio.Play("AxeGround", hit.point, 1f, GameAudio.WeaponPitch(weapon) * .82f);
                return;
            }
            if (!dust) return;
            // 먼지·파편은 연출만 담당하고 넓은 충격파 피해는 만들지 않습니다.
            int count = 32;
            for (int i = 0; i < count; i++)
            {
                var outward = Quaternion.AngleAxis(i * 137.5f, Vector3.up) * Vector3.forward;
                dust.Emit(new ParticleSystem.EmitParams {
                    position = hit.point + Vector3.up * .06f + outward * Random.Range(.03f, .14f),
                    velocity = outward * Random.Range(.5f, 3.1f) + Vector3.up * Random.Range(.25f, .85f),
                    startSize = Random.Range(.20f, .62f),
                    startLifetime = Random.Range(.32f, .65f),
                    startColor = new Color(.43f, .36f, .27f, .65f), rotation = Random.Range(0, 360)
                }, 1);
            }
            GameAudio.Play("AxeGround", hit.point, .9f, GameAudio.WeaponPitch(weapon));
        }

        public void Release()
        {
            if (!Attacking) return;
            startOffset = bladeHead.position - owner.SwordCentre; startRotation = model.rotation;
            stage = -1; releasing = true; releaseAt = Time.time;
            if (trail) trail.enabled = false;
        }

        public void Stow()
        {
            SkillControlled = false;
            stage = -1; releasing = false;
            if (model) model.gameObject.SetActive(false);
            if (trail) trail.enabled = false;
        }
    }
}
