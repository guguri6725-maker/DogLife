using System.Collections.Generic;
using UnityEngine;

namespace DogLife
{
    // 몸체·검·검격은 Hierarchy에 배치합니다. 로컬 플레이어 입력이나 카메라는 소유하지 않습니다.
    [DisallowMultipleComponent]
    public sealed class OpponentPlayerDummy : MonoBehaviour
    {
        public CombatHealth health;
        public MeshRenderer bodyRenderer;
        public CapsuleCollider bodyCollider;
        [Header("검 공격 시연")]
        public bool repeatSwordAttack;
        public Transform sword;
        public MeshFilter swordMesh;
        public LineRenderer swordArc;
        [Min(.5f)] public float reach = 2.6f;
        [Min(.2f)] public float windup = .6f;
        [Min(.1f)] public float cutDuration = .28f;
        [Min(.1f)] public float recovery = .45f;
        [Min(.2f)] public float comboRest = 1.4f;
        [Min(0)] public float damage = 1;
        public bool IsSwinging => attacking && Time.time >= began + windup && Time.time < began + windup + cutDuration;
        public int CompletedSwings { get; private set; }
        readonly Collider[] hits = new Collider[32];
        readonly HashSet<CombatHealth> struck = new HashSet<CombatHealth>();
        readonly Vector3[] arcPoints = new Vector3[49];
        MaterialPropertyBlock bodyProperties, arcProperties;
        Vector3 bodyPosition, tipLocal, middleLocal, previousTip;
        Quaternion bodyRotation, bladeRestRotation;
        SpiritSwordCut cut;
        bool attacking, sweepStarted, countedSwing;
        int combo;
        float began, nextAttack, lastHit = -100, diedAt = -1;
        static readonly int Sweep = Shader.PropertyToID("_Sweep");
        static readonly int Frames = Shader.PropertyToID("_AnimFrames");
        static readonly int HitFlash = Shader.PropertyToID("_HitFlash");

        void Awake()
        {
            bodyProperties = new MaterialPropertyBlock(); arcProperties = new MaterialPropertyBlock();
            if (bodyRenderer)
            {
                bodyPosition = bodyRenderer.transform.localPosition;
                bodyRotation = bodyRenderer.transform.localRotation;
            }
            if (sword && swordMesh)
            {
                var bounds = swordMesh.sharedMesh.bounds;
                middleLocal = sword.InverseTransformPoint(swordMesh.transform.TransformPoint(bounds.center));
                tipLocal = sword.InverseTransformPoint(swordMesh.transform.TransformPoint(bounds.center + Vector3.up * bounds.extents.y));
                bladeRestRotation = Quaternion.Euler(-12, 0, 65);
            }
        }
        void OnEnable()
        {
            if (health) health.Damaged += OnDamaged;
            nextAttack = Time.time + 1.2f;
            attacking = false; diedAt = -1;
        }
        void OnDamaged(float amount)
        {
            lastHit = Time.time;
            // 맞으면 준비 중인 검격을 취소하고 짧은 경직 뒤에 다시 시작합니다.
            attacking = false; nextAttack = Time.time + .8f;
            if (swordArc) swordArc.enabled = false;
        }
        void Update()
        {
            if (!health || health.Dead || !repeatSwordAttack || !sword || !swordArc || !bodyCollider)
            {
                attacking = false;
                if (swordArc) swordArc.enabled = false;
                return;
            }
            if (CombatFeedback.Paused(this)) { if (attacking) began += Time.deltaTime; return; }
            if (!attacking && Time.time >= nextAttack)
            {
                // 플레이어와 같은 검격 곡선을 사용하며 정해진 방향에서만 시연합니다.
                int stage = combo == 2 ? 4 : combo;
                cut = new SpiritSwordCut(bodyCollider.bounds, transform.forward, reach, stage, false);
                for (int i = 0; i < arcPoints.Length; i++) arcPoints[i] = cut.Point(i / (float)(arcPoints.Length - 1));
                swordArc.SetPositions(arcPoints);
                began = Time.time; attacking = true; sweepStarted = countedSwing = false; struck.Clear();
            }
            if (!attacking) return;
            float elapsed = Time.time - began;
            if (elapsed < windup) return;
            if (!sweepStarted) { previousTip = cut.Point(0); sweepStarted = true; }
            float u = Mathf.Clamp01((elapsed - windup) / cutDuration);
            float progress = Mathf.SmoothStep(0, 1, u);
            var tip = cut.Point(progress);
            if (!countedSwing)
            {
                // 검 끝과 몸 사이도 쓸어 가까운 플레이어가 검 안쪽에서 빠지는 것을 막습니다.
                // 두 영역이 겹쳐도 struck가 한 검격당 한 번만 피해를 허용합니다.
                float hitRadius = Mathf.Max(.025f, swordArc.widthMultiplier * .5f);
                ApplySweep(previousTip, tip, hitRadius);
                int samples = Mathf.Max(1, Mathf.CeilToInt(Vector3.Distance(previousTip, tip) / .15f));
                for (int sample = 0; sample <= samples; sample++)
                    ApplySweep(bodyCollider.bounds.center, Vector3.Lerp(previousTip, tip, sample / (float)samples), hitRadius);
                if (u >= 1) { countedSwing = true; CompletedSwings++; }
            }
            previousTip = tip;
            if (elapsed >= windup + cutDuration + recovery)
            {
                attacking = false; combo = (combo + 1) % 3;
                nextAttack = Time.time + (combo == 0 ? comboRest : .12f);
            }
        }
        void ApplySweep(Vector3 from, Vector3 to, float radius)
        {
            int count = Physics.OverlapCapsuleNonAlloc(from, to, radius, hits, ~0, QueryTriggerInteraction.Collide);
            for (int i = 0; i < count; i++)
            {
                if (!MonsterHurtbox.Accepts(hits[i])) continue;
                var target = hits[i].GetComponentInParent<CombatHealth>();
                if (!target || !target.player || target.Dead || struck.Contains(target)) continue;
                var point = hits[i].ClosestPoint(to);
                var origin = bodyCollider.bounds.center;
                var delta = point - origin;
                if (Physics.Raycast(origin, delta.normalized, delta.magnitude, 1 << 8, QueryTriggerInteraction.Ignore)) continue;
                struck.Add(target);
                CombatFeedback.DealDamage(target, damage, point, transform.forward, 1, transform, new Color(1, .7f, .4f), hitSlow: false, cameraFeedback: false);
            }
        }
        void LateUpdate()
        {
            if (!health || !bodyRenderer) return;
            if (health.Dead && diedAt < 0) diedAt = Time.time;
            if (!health.Dead && diedAt >= 0) { diedAt = -1; combo = 0; nextAttack = Time.time + 1.2f; }
            float hitAge = Time.time - lastHit;
            float recoil = hitAge < .32f ? Mathf.Sin(Mathf.PI * Mathf.Clamp01(hitAge / .32f)) * (1 - hitAge / .32f) : 0;
            float preparation = attacking ? Mathf.Clamp01((Time.time - began) / windup) : 0;
            if (IsSwinging) preparation *= 1 - Mathf.Clamp01((Time.time - began - windup) / cutDuration);
            else if (attacking && Time.time > began + windup) preparation = 0;
            var body = bodyRenderer.transform;
            body.localPosition = bodyPosition + new Vector3(0, health.Dead ? 0 : Mathf.Sin(Time.time * 1.7f) * .008f, -.10f * recoil - .06f * preparation);
            body.localRotation = bodyRotation * Quaternion.Euler(-7 * recoil - 3 * preparation, 0, 0);
            bodyRenderer.GetPropertyBlock(bodyProperties);
            // 실제 털색 계산 뒤에 섬광을 적용하여 플레이어와 같은 피격 반짝임을 표시합니다.
            bodyProperties.SetFloat(HitFlash, health.BodyHitFlash);
            float frame = health.Dead ? 419 + Mathf.Min((Time.time - diedAt) * 30, 39) : 289;
            bodyProperties.SetVector(Frames, new Vector4(Mathf.Floor(frame), Mathf.Min(Mathf.Floor(frame) + 1, health.Dead ? 458 : 289), frame % 1, 0));
            bodyRenderer.SetPropertyBlock(bodyProperties);
            if (sword && swordMesh) DrawSword();
        }
        void DrawSword()
        {
            sword.gameObject.SetActive(!health.Dead);
            if (health.Dead) return;
            var home = transform.TransformPoint(new Vector3(1.15f, 1.15f, .38f));
            var homeRotation = transform.rotation * bladeRestRotation;
            var destination = home;
            var rotation = homeRotation;
            float age = Time.time - began;
            if (attacking)
            {
                float u = Mathf.Clamp01((age - windup) / cutDuration);
                float progress = Mathf.SmoothStep(0, 1, u);
                var tip = cut.Point(progress);
                var tangent = (cut.Point(Mathf.Min(1, progress + .02f)) - cut.Point(Mathf.Max(0, progress - .02f))).normalized;
                var axis = (tangent * .7f + (tip - bodyCollider.bounds.center).normalized * .3f).normalized;
                // 검을 올릴 때 손잡이가 바닥으로 파고들지 않도록 날의 세로 각도를 제한합니다.
                float bladeLength = Mathf.Max(.01f, Vector3.Scale(tipLocal, sword.lossyScale).magnitude);
                float rise = Mathf.Clamp01((tip.y - bodyCollider.bounds.min.y - .12f) / bladeLength);
                if (axis.y > rise) axis = Vector3.ProjectOnPlane(axis, Vector3.up).normalized * Mathf.Sqrt(1 - rise * rise) + Vector3.up * rise;
                var normal = Vector3.Cross(axis, transform.forward).normalized;
                if (normal.sqrMagnitude < .001f) normal = transform.right;
                rotation = Quaternion.LookRotation(normal, Vector3.Cross(normal, axis));
                destination = tip - rotation * Vector3.Scale(sword.lossyScale, tipLocal - middleLocal);
                float prepareBlend = Mathf.SmoothStep(0, 1, Mathf.Clamp01(age / windup));
                float returnBlend = Mathf.SmoothStep(0, 1, Mathf.Clamp01((age - windup - cutDuration) / recovery));
                destination = Vector3.Lerp(home, destination, prepareBlend * (1 - returnBlend));
                rotation = Quaternion.Slerp(homeRotation, rotation, prepareBlend * (1 - returnBlend));
                if (swordArc)
                {
                    swordArc.enabled = age >= windup && age < windup + cutDuration + recovery * .85f;
                    float ribbonAge = age < windup + cutDuration ? .29f * u : Mathf.Lerp(.29f, 1, returnBlend);
                    arcProperties.SetVector(Sweep, new Vector4(0, combo * 1.73f, combo == 2 ? 1 : 0, ribbonAge));
                    swordArc.SetPropertyBlock(arcProperties);
                }
            }
            else if (swordArc) swordArc.enabled = false;
            float follow = 1 - Mathf.Exp(-Time.deltaTime * (IsSwinging ? 70 : 15));
            var origin = destination - rotation * Vector3.Scale(sword.lossyScale, middleLocal);
            sword.SetPositionAndRotation(Vector3.Lerp(sword.position, origin, follow), Quaternion.Slerp(sword.rotation, rotation, follow));
        }
        void OnDisable()
        {
            if (health) health.Damaged -= OnDamaged;
            if (bodyRenderer) { bodyRenderer.SetPropertyBlock(null); bodyRenderer.transform.SetLocalPositionAndRotation(bodyPosition, bodyRotation); }
            if (swordArc) swordArc.enabled = false;
        }
    }
}
