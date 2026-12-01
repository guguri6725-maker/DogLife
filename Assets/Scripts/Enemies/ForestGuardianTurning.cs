using UnityEngine;

namespace DogLife
{
    // 한 발걸음의 목표를 고정하고, 접지한 다리는 원래 뼈 길이로 풀어 회전합니다.
    [DefaultExecutionOrder(2000)]
    public sealed class ForestGuardianTurning : MonoBehaviour
    {
        public ForestGuardianEncounter encounter;
        public Animator animator;
        public Transform body, neck, head;
        public Transform[] limbBones = new Transform[12];
        public ForestGuardianFootfall footfall;
        public LayerMask groundMask = 1 << 8;
        [Header("발을 짚는 회전")]
        public float stepAngle = 30, stepSeconds = 2.2f;
        public float frontLift = .65f, hindLift = .35f;
        [Header("고개 추적")]
        public float headLimit = 12, headSmoothSeconds = .3f;
        public bool Active { get; private set; }
        public int CompletedSteps { get; private set; }
        public float HeadYaw => headYaw;
        public float MaximumFootError { get; private set; }
        public float LockedYaw => startYaw + deltaYaw;

        Transform[] pose;
        Vector3[] positions;
        Quaternion[] rotations;
        Vector3[] releasedPositions;
        Quaternion[] releasedRotations;
        float releasedAt = -100;
        readonly Vector3[] feet = new Vector3[4], targets = new Vector3[4];
        readonly Quaternion[] wrists = new Quaternion[4];
        readonly Vector3[] bends = new Vector3[4];
        readonly float[] upperLengths = new float[4], lowerLengths = new float[4];
        readonly bool[] landed = new bool[4];
        readonly RaycastHit[] groundHits = new RaycastHit[32];
        float elapsed, duration, startYaw, deltaYaw, headYaw, headVelocity;
        Quaternion neckBase, headBase;
        bool headApplied;

        void Update() { RestoreHead(); }
        public void RestoreHead()
        {
            if (!headApplied) return;
            if (neck) neck.localRotation = neckBase;
            if (head) head.localRotation = headBase;
            headApplied = false;
        }
        public bool Begin(Vector3 direction)
        {
            if (Active || !isActiveAndEnabled || !body || !animator || limbBones.Length != 12) return false;
            foreach (var bone in limbBones) if (!bone) return false;
            direction.y = 0;
            if (direction.sqrMagnitude < .01f) return false;
            RestoreHead();
            startYaw = transform.eulerAngles.y;
            deltaYaw = Mathf.Clamp(Mathf.DeltaAngle(startYaw, Quaternion.LookRotation(direction).eulerAngles.y), -stepAngle, stepAngle);
            if (Mathf.Abs(deltaYaw) < 1) return false;
            duration = Mathf.Max(1.1f, stepSeconds * Mathf.Abs(deltaYaw) / Mathf.Max(1, stepAngle));
            if (pose == null)
            {
                pose = body.GetComponentsInChildren<Transform>();
                positions = new Vector3[pose.Length]; rotations = new Quaternion[pose.Length];
                releasedPositions = new Vector3[pose.Length]; releasedRotations = new Quaternion[pose.Length];
            }
            for (int i = 0; i < pose.Length; i++)
            { positions[i] = pose[i].localPosition; rotations[i] = pose[i].localRotation; }
            var finalTurn = Quaternion.AngleAxis(deltaYaw, Vector3.up);
            for (int i = 0; i < 4; i++)
            {
                int k = i * 3;
                feet[i] = limbBones[k + 2].position;
                targets[i] = transform.position + finalTurn * (feet[i] - transform.position);
                float oldGround, newGround;
                if (Ground(feet[i], out oldGround) && Ground(targets[i], out newGround))
                    targets[i].y += Mathf.Clamp(newGround - oldGround, -.45f, .45f);
                wrists[i] = limbBones[k + 2].rotation;
                bends[i] = limbBones[k + 1].position - limbBones[k].position;
                upperLengths[i] = bends[i].magnitude;
                lowerLengths[i] = Vector3.Distance(limbBones[k + 1].position, feet[i]);
                landed[i] = false;
            }
            elapsed = 0; releasedAt = -100; MaximumFootError = 0; Active = true; animator.speed = 0;
            return true;
        }
        public void Tick()
        {
            if (!Active) return;
            elapsed = Mathf.Min(duration, elapsed + Time.deltaTime);
            float t = elapsed / duration;
            // 앞손을 짚은 뒤 몸이 따라오고, 동작 끝에서는 회전 속도가 0이 됩니다.
            float weight = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.20f, .87f, t));
            transform.rotation = Quaternion.Euler(0, startYaw + deltaYaw * weight, 0);
            if (elapsed < duration) return;
            CompletedSteps++;
            Cancel();
        }
        public void Cancel()
        {
            RestoreHead();
            if (!Active) return;
            for (int i = 0; i < pose.Length; i++) if (pose[i])
            { releasedPositions[i] = pose[i].localPosition; releasedRotations[i] = pose[i].localRotation; }
            releasedAt = Time.time;
            RestorePose(); Active = false;
            if (animator)
            {
                animator.speed = 1;
                animator.CrossFadeInFixedTime("Idle", .25f, 0, 0);
            }
        }
        void RestorePose()
        {
            if (pose == null) return;
            for (int i = 0; i < pose.Length; i++) if (pose[i])
            { pose[i].localPosition = positions[i]; pose[i].localRotation = rotations[i]; }
        }
        void LateUpdate()
        {
            if (!encounter || encounter.AttackActive || encounter.State == ForestGuardianEncounter.Behaviour.Dead) return;
            if (Active)
            {
                RestorePose();
                float t = elapsed / duration;
                body.position -= Vector3.up * (.16f * Mathf.Sin(Mathf.PI * t));
                for (int i = 0; i < 4; i++)
                {
                    // 회전 쪽 앞손 → 반대 앞손 → 같은 순서의 뒷발입니다.
                    int first = deltaYaw > 0 ? 0 : 1;
                    int order = (i % 2 == first ? 0 : 1);
                    float from = i < 2 ? .02f + order * .24f : .38f + order * .14f;
                    float to = i < 2 ? .31f + order * .25f : .74f + order * .16f;
                    float u = Mathf.InverseLerp(from, to, t);
                    var target = Vector3.Lerp(feet[i], targets[i], Mathf.SmoothStep(0, 1, u))
                        + Vector3.up * ((i < 2 ? frontLift : hindLift) * Mathf.Sin(Mathf.PI * u));
                    Solve(i, target, u);
                    if (!landed[i] && t >= to)
                    { landed[i] = true; if (footfall) footfall.Land(i, false); }
                }
            }
            else if (pose != null && Time.time - releasedAt < .25f)
            {
                // 절차적으로 짚은 자세에서 Idle로 돌아갈 때도 관절이 한 프레임에 튀지 않게 합니다.
                float blend = Mathf.SmoothStep(0, 1, (Time.time - releasedAt) / .25f);
                for (int i = 0; i < pose.Length; i++) if (pose[i])
                {
                    pose[i].localPosition = Vector3.Lerp(releasedPositions[i], pose[i].localPosition, blend);
                    pose[i].localRotation = Quaternion.Slerp(releasedRotations[i], pose[i].localRotation, blend);
                }
            }
            ApplyHead();
        }
        void ApplyHead()
        {
            if (!head || !neck) return;
            float wanted = 0;
            if (encounter.State == ForestGuardianEncounter.Behaviour.Chasing
                || encounter.State == ForestGuardianEncounter.Behaviour.Alerted)
            {
                var aim = Vector3.ProjectOnPlane(encounter.ObservedPlayerPosition - transform.position, Vector3.up);
                wanted = Mathf.Clamp(Vector3.SignedAngle(transform.forward, aim, Vector3.up), -headLimit, headLimit);
            }
            headYaw = Mathf.SmoothDampAngle(headYaw, wanted, ref headVelocity, headSmoothSeconds, 45);
            neckBase = neck.localRotation; headBase = head.localRotation;
            neck.rotation = Quaternion.AngleAxis(headYaw * .35f, Vector3.up) * neck.rotation;
            head.rotation = Quaternion.AngleAxis(headYaw * .65f, Vector3.up) * head.rotation;
            headApplied = true;
        }
        void Solve(int i, Vector3 target, float footProgress)
        {
            int k = i * 3;
            var upper = limbBones[k]; var lower = limbBones[k + 1]; var end = limbBones[k + 2];
            var shoulder = upper.position;
            var v = target - shoulder;
            float a = upperLengths[i], b = lowerLengths[i];
            float length = Mathf.Clamp(v.magnitude, Mathf.Abs(a - b) + .01f, a + b - .01f);
            var axis = v.sqrMagnitude > .0001f ? v.normalized : Vector3.down;
            var bend = Vector3.ProjectOnPlane(bends[i], axis).normalized;
            if (bend.sqrMagnitude < .01f) bend = transform.right * (i % 2 == 0 ? 1 : -1);
            float along = (a * a - b * b + length * length) / (2 * length);
            var elbow = shoulder + axis * along + bend * Mathf.Sqrt(Mathf.Max(0, a * a - along * along));
            upper.rotation = Quaternion.FromToRotation(lower.position - shoulder, elbow - shoulder) * upper.rotation;
            lower.rotation = Quaternion.FromToRotation(end.position - lower.position, shoulder + axis * length - lower.position) * lower.rotation;
            end.rotation = Quaternion.AngleAxis(deltaYaw * Mathf.SmoothStep(0, 1, footProgress), Vector3.up) * wrists[i];
            MaximumFootError = Mathf.Max(MaximumFootError, Vector3.Distance(end.position, target));
        }
        bool Ground(Vector3 point, out float height)
        {
            height = point.y;
            int n = Physics.RaycastNonAlloc(point + Vector3.up * 8, Vector3.down, groundHits, 20, groundMask, QueryTriggerInteraction.Ignore);
            float nearest = float.PositiveInfinity;
            for (int i = 0; i < n; i++)
            {
                var hit = groundHits[i];
                if (hit.transform.IsChildOf(transform) || hit.normal.y < .65f || hit.distance >= nearest) continue;
                nearest = hit.distance; height = hit.point.y;
            }
            return nearest < float.PositiveInfinity;
        }
        void OnDisable() { Cancel(); RestoreHead(); }
    }
}
