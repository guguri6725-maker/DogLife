using System.Collections.Generic;
using UnityEngine;

namespace DogLife
{
    // 현재 공격 자세에서 무게를 잃고 쓰러진 뒤 마지막 관절 자세를 그대로 보존합니다.
    [DefaultExecutionOrder(19000)]
    public sealed class ForestGuardianDeath : MonoBehaviour
    {
        public CombatHealth health;
        public ForestGuardianEncounter encounter;
        public Animator animator;
        public AnimationClip idlePose;
        public Transform body, neck, head;
        public Transform[] limbBones = new Transform[12];
        public SkinnedMeshRenderer torso;
        public ForestGuardianFootfall footfall;
        public LayerMask groundMask = 1 << 8;
        [Min(3)] public float duration = 4.2f;
        [Range(50,85)] public float fallAngle = 72;
        public bool Dying { get; private set; }
        public bool Settled { get; private set; }
        public float Elapsed { get; private set; }

        Transform[] bones;
        Vector3[] restPositions, startPositions;
        Quaternion[] restRotations, startRotations;
        readonly Vector3[] feet = new Vector3[4], finalFeet = new Vector3[4], bends = new Vector3[4];
        readonly Quaternion[] wrists = new Quaternion[4];
        readonly float[] upperLengths = new float[4], lowerLengths = new float[4];
        readonly RaycastHit[] hits = new RaycastHit[32];
        readonly List<Vector3> supports = new List<Vector3>(26);
        MaterialPropertyBlock coreBlock;
        float[] ribWeights;
        float side = 1;
        bool impact;

        void OnEnable() { if (health) health.Died += Begin; }
        void OnDisable() { if (health) health.Died -= Begin; }

        void Begin()
        {
            if (Dying || Settled || !body || !animator || !idlePose || limbBones.Length != 12) return;
            foreach (var bone in limbBones) if (!bone) return;
            bones = body.GetComponentsInChildren<Transform>();
            startPositions = new Vector3[bones.Length]; restPositions = new Vector3[bones.Length];
            startRotations = new Quaternion[bones.Length]; restRotations = new Quaternion[bones.Length];
            for (int i = 0; i < bones.Length; i++)
            { startPositions[i] = bones[i].localPosition; startRotations[i] = bones[i].localRotation; }
            var laser = encounter ? encounter.laser : null;
            ribWeights = laser ? new float[laser.ribs.Length] : new float[0];
            for (int i = 0; i < ribWeights.Length; i++)
                if (laser.ribs[i]) ribWeights[i] = laser.ribs[i].GetBlendShapeWeight(0);
            coreBlock = new MaterialPropertyBlock();
            if (laser && laser.coreRenderer) laser.coreRenderer.GetPropertyBlock(coreBlock);

            // 취소 함수가 원래 자세로 복구하기 전에 위에서 현재 자세를 보관합니다.
            if (encounter) encounter.StopForDeath();
            var response = GetComponent<ForestGuardianHitResponse>();
            if (response) response.enabled = false;
            var feedback = GetComponent<CombatFeedback>();
            if (feedback) feedback.enabled = false;
            if (footfall) footfall.enabled = false;
            animator.enabled = false;
            foreach (var c in GetComponentsInChildren<Collider>()) c.enabled = false;

            idlePose.SampleAnimation(gameObject, 0);
            for (int i = 0; i < bones.Length; i++)
            { restPositions[i] = bones[i].localPosition; restRotations[i] = bones[i].localRotation; }
            CacheSupports();
            // 바닥이 없는 쪽으로 넘어지지 않도록 양옆의 지면 높이를 비교합니다.
            float left, right;
            bool hasRight = Ground(body.position + transform.right * 4, out right);
            bool hasLeft = Ground(body.position - transform.right * 4, out left);
            side = !hasRight || (hasLeft && right - left > 1.5f) ? -1 : 1;
            for (int i = 0; i < 4; i++)
            {
                int k = i * 3;
                feet[i] = limbBones[k + 2].position; wrists[i] = limbBones[k + 2].rotation;
                bends[i] = limbBones[k + 1].position - limbBones[k].position;
                upperLengths[i] = bends[i].magnitude;
                lowerLengths[i] = Vector3.Distance(limbBones[k + 1].position, feet[i]);
            }
            PoseBody(4.2f);
            for (int i = 0; i < 4; i++)
            {
                var root = limbBones[i * 3].position;
                float outward = i % 2 == 0 ? 1 : -1;
                // 아래쪽 팔은 앞에 펼치고 위쪽 팔은 조금 굽혀 몸 앞에서 쉬게 합니다.
                finalFeet[i] = root + transform.forward * (i < 2 ? (outward == side ? 6.9f : 4.8f) : -2.2f)
                    + transform.right * (i < 2 ? outward * 1.3f + side * 1.2f : outward * 1.8f + side * 1.8f);
                float ground;
                if (!Ground(finalFeet[i], out ground)) ground = transform.position.y;
                finalFeet[i].y = ground + 1.85f;
            }
            for (int i = 0; i < bones.Length; i++)
            { bones[i].localPosition = startPositions[i]; bones[i].localRotation = startRotations[i]; }
            Dying = true; Elapsed = 0; impact = false;
        }

        void LateUpdate()
        {
            if (!Dying || Settled) return;
            Elapsed = Mathf.Min(duration, Elapsed + Time.deltaTime);
            float t = Elapsed * 4.2f / Mathf.Max(3, duration);
            RestoreRest(); PoseBody(t);
            for (int i = 0; i < 4; i++)
            {
                bool front = i < 2;
                float delay = front ? (i % 2 == (side > 0 ? 0 : 1) ? 1.05f : 1.45f) : .85f;
                float release = Smooth(delay, front ? 3.35f : 2.85f, t);
                var target = Vector3.Lerp(feet[i], finalFeet[i], release);
                Solve(i, target, Smooth(1, 2.7f, t));
            }
            // 레이저·포효·발걸음 도중 사망해도 직전 프레임에서 부드럽게 이어집니다.
            float enter = Smooth(0, .8f, t);
            for (int i = 0; i < bones.Length; i++)
            {
                bones[i].localPosition = Vector3.Lerp(startPositions[i], bones[i].localPosition, enter);
                bones[i].localRotation = Quaternion.Slerp(startRotations[i], bones[i].localRotation, enter);
            }
            var laser = encounter ? encounter.laser : null;
            if (laser)
            {
                for (int i = 0; i < ribWeights.Length; i++) if (laser.ribs[i])
                    laser.ribs[i].SetBlendShapeWeight(0, ribWeights[i] * (1 - Smooth(.2f, 2, t)));
                if (laser.coreRenderer)
                {
                    coreBlock.SetFloat("_Life", 1 - Smooth(.35f, 4.05f, t));
                    laser.coreRenderer.SetPropertyBlock(coreBlock);
                }
            }
            if (!impact && t >= 2.85f) { impact = true; Land(); }
            if (Elapsed >= duration) { Settled = true; Dying = false; }
        }

        void RestoreRest()
        {
            for (int i = 0; i < bones.Length; i++)
            { bones[i].localPosition = restPositions[i]; bones[i].localRotation = restRotations[i]; }
        }
        static float Smooth(float from, float to, float t) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(from, to, t));
        void PoseBody(float t)
        {
            float brace = Smooth(.3f, 1.25f, t), fall = Smooth(1.2f, 3.15f, t);
            float recoil = Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / .65f));
            float roll = side * (8 * brace + (fallAngle - 8) * fall);
            body.position += transform.right * side * (brace * .25f + fall * 1.7f)
                - Vector3.up * (brace * 1.4f + fall * 5.8f) - transform.forward * recoil * .25f;
            body.rotation = Quaternion.AngleAxis(-roll, transform.forward)
                * Quaternion.AngleAxis(-4 * recoil + 5 * brace * (1 - fall), transform.right) * body.rotation;
            // 실제 몸통 메시의 지지점을 검사하므로 넓은 박스 때문에 시체가 공중에 뜨지 않습니다.
            float lift = 0;
            foreach (var local in supports)
            {
                var point = body.TransformPoint(local); float ground;
                if (Ground(point, out ground)) lift = Mathf.Max(lift, ground + .06f - point.y);
            }
            body.position += Vector3.up * lift;
            float settle = Smooth(2.8f, 4.2f, t);
            // 처음에는 고개를 버티고, 몸이 닿은 다음 목의 힘이 풀리며 팔 위로 내려앉습니다.
            if (neck) neck.rotation = Quaternion.AngleAxis(roll * (.66f - .4167f * settle), transform.forward)
                * Quaternion.AngleAxis(7 * brace + 25 * settle, transform.right) * neck.rotation;
            if (head) head.rotation = Quaternion.AngleAxis(roll * .18f * (1 - settle), transform.forward)
                * Quaternion.AngleAxis(17 * settle, transform.right) * head.rotation;
        }

        void Solve(int i, Vector3 target, float collapse)
        {
            int k = i * 3;
            var upper = limbBones[k]; var lower = limbBones[k + 1]; var end = limbBones[k + 2];
            var shoulder = upper.position; var delta = target - shoulder;
            float a = upperLengths[i], b = lowerLengths[i];
            float length = Mathf.Clamp(delta.magnitude, Mathf.Abs(a - b) + .015f, a + b - .015f);
            var axis = delta.sqrMagnitude > .0001f ? delta.normalized : Vector3.down;
            float along = (a * a - b * b + length * length) / (2 * length);
            float height = Mathf.Sqrt(Mathf.Max(0, a * a - along * along));
            var center = shoulder + axis * along;
            var oldBend = Vector3.ProjectOnPlane(bends[i], axis).normalized;
            var up = Vector3.ProjectOnPlane(Vector3.up, axis).normalized;
            var outward = Vector3.Cross(axis, up).normalized;
            if (Vector3.Dot(outward, transform.right) * (i % 2 == 0 ? 1 : -1) < 0) outward = -outward;
            float ground;
            if (!Ground(center, out ground)) ground = transform.position.y;
            float elevation = Mathf.Clamp((ground + (i < 2 ? 1.5f : .95f) - center.y)
                / Mathf.Max(.01f, height * up.y), -.45f, 1);
            var restingBend = up * elevation + outward * Mathf.Sqrt(1 - elevation * elevation);
            // 무릎·팔꿈치뿐 아니라 관절 사이의 두꺼운 가지도 작은 돌 위에 놓이게 합니다.
            for (int attempt = 0; attempt < 3 && collapse > 0; attempt++)
            {
                var restingElbow = center + restingBend * height;
                float correction = 0;
                for (int sample = 0; sample < 3; sample++)
                {
                    var point = sample == 0 ? restingElbow : Vector3.Lerp(restingElbow,
                        sample == 1 ? shoulder : shoulder + axis * length, .5f);
                    // 가지 중심선 옆에 걸린 작은 돌도 메시 두께 안에서 함께 검사합니다.
                    float radius = i < 2 ? .85f : 1.1f;
                    for (int x = -1; x <= 1; x++) for (int z = -1; z <= 1; z++)
                        if (Ground(point + new Vector3(x * radius, 0, z * radius), out ground))
                            correction = Mathf.Max(correction,
                                (ground + (i < 2 ? .85f : .65f) - point.y) * (sample == 0 ? 1 : 2));
                }
                if (correction <= .01f) break;
                elevation = Mathf.Clamp(elevation + correction / Mathf.Max(.01f, height * up.y), -.45f, 1);
                restingBend = up * elevation + outward * Mathf.Sqrt(1 - elevation * elevation);
            }
            var bend = Vector3.Slerp(oldBend, restingBend, collapse).normalized;
            if (bend.sqrMagnitude < .01f) bend = transform.right;
            var elbow = center + bend * height;
            upper.rotation = Quaternion.FromToRotation(lower.position - shoulder, elbow - shoulder) * upper.rotation;
            lower.rotation = Quaternion.FromToRotation(end.position - lower.position, shoulder + axis * length - lower.position) * lower.rotation;
            end.rotation = Quaternion.AngleAxis((i % 2 == 0 ? 12 : -12) * collapse, Vector3.up) * wrists[i];
        }

        void CacheSupports()
        {
            supports.Clear();
            if (!torso) return;
            // 임포트 메시의 100배 축척을 포함한 로컬 좌표로 받아 월드 변환 중복을 피합니다.
            var mesh = new Mesh(); torso.BakeMesh(mesh, true);
            var vertices = mesh.vertices;
            var toBody = body.worldToLocalMatrix * torso.transform.localToWorldMatrix;
            for (int i = 0; i < vertices.Length; i++) vertices[i] = toBody.MultiplyPoint3x4(vertices[i]);
            // 26방향 극점을 한 번만 골라 사망 중 접지 검사 비용을 제한합니다.
            for (int x = -1; x <= 1; x++) for (int y = -1; y <= 1; y++) for (int z = -1; z <= 1; z++)
            {
                if (x == 0 && y == 0 && z == 0) continue;
                var direction = new Vector3(x, y, z); float best = float.NegativeInfinity; Vector3 support = Vector3.zero;
                foreach (var vertex in vertices)
                {
                    float score = Vector3.Dot(vertex, direction);
                    if (score > best) { best = score; support = vertex; }
                }
                supports.Add(support);
            }
            Destroy(mesh);
        }
        bool Ground(Vector3 point, out float height)
        {
            height = transform.position.y;
            // 머리 위 아치·나뭇가지를 발판으로 오인하지 않도록 이동 지면 부근에서만 검사합니다.
            int count = Physics.RaycastNonAlloc(new Vector3(point.x, transform.position.y + 2.5f, point.z),
                Vector3.down, hits, 9, groundMask, QueryTriggerInteraction.Ignore);
            float distance = float.PositiveInfinity;
            for (int i = 0; i < count; i++)
            {
                if (hits[i].transform.IsChildOf(transform) || hits[i].normal.y < .5f || hits[i].distance >= distance) continue;
                distance = hits[i].distance; height = hits[i].point.y;
            }
            return distance < float.PositiveInfinity;
        }
        void Land()
        {
            if (!footfall || !footfall.dust) return;
            float ground; Ground(body.position, out ground);
            var point = new Vector3(body.position.x, ground + .12f, body.position.z);
            // 기존 발자국 먼지를 낮고 넓게 한 번만 내보냅니다. 새 사운드는 추가하지 않습니다.
            var dust = footfall.dust; dust.Play(false);
            for (int i = 0; i < 55; i++)
            {
                var radial = Quaternion.AngleAxis(i * 137.5f, Vector3.up) * Vector3.forward;
                dust.Emit(new ParticleSystem.EmitParams {
                    position = point + radial * Random.Range(.3f, 2.7f),
                    velocity = radial * Random.Range(.6f, 1.8f) + Vector3.up * .3f,
                    startLifetime = Random.Range(1.4f, 2), startSize = Random.Range(.9f, 1.8f),
                    startColor = new Color(.8f, .76f, .65f, .65f)
                }, 1);
            }
        }
    }
}
