using UnityEngine;

namespace DogLife
{
    public sealed partial class ValleyBambooCage
    {
        [Tooltip("Hierarchy의 꺾이는 윗부분에 만든 물리 파츠를 줄기 순서대로 연결합니다.")]
        public Rigidbody[] fragmentBodies;
        public CapsuleCollider[] fragmentColliders;

        Vector3 impactPoint;
        bool hasImpact;
        Vector3[] fallDirections, fallAxes;
        Quaternion[] fractureRotations, stumpRotations;
        float[] fractureDelays, hingeDurations;
        bool[] released;

        void InitializeFragments()
        {
            int count = StemCount;
            fallDirections = new Vector3[count]; fallAxes = new Vector3[count];
            fractureRotations = new Quaternion[count]; stumpRotations = new Quaternion[count];
            fractureDelays = new float[count]; hingeDurations = new float[count];
            released = new bool[count];
        }

        void RememberImpact(float amount, Vector3 point)
        {
            if (IsPreview || IsBreaking) return;
            impactPoint = point; hasImpact = true;
        }
        internal void ApplyNetworkImpact(Vector3 point, float age)
        {
            impactPoint = point; hasImpact = true; hitAt = Time.time - age;
        }

        // 전역 게임 난수에는 영향을 주지 않고 줄기별 속도와 순서에 작은 차이를 줍니다.
        static float Variation(int index, float salt) =>
            Mathf.Repeat(Mathf.Sin((index + 1) * 12.9898f + salt * 78.233f) * 43758.5453f, 1);

        void AnimateHitSway()
        {
            float age = Time.time - hitAt;
            for (int i = 0; i < StemCount; i++)
            {
                var away = Vector3.ProjectOnPlane(stems[i].position - impactPoint, Vector3.up);
                float localAge = age - Mathf.Min(.1f, away.magnitude * .025f);
                float angle = hasImpact && localAge > 0 && localAge < .4f
                    ? Mathf.Sin(localAge * 38) * Mathf.Exp(-localAge * 12) * 2.5f : 0;
                var axis = Vector3.Cross(Vector3.up, away.sqrMagnitude > .01f ? away.normalized : transform.forward);
                stems[i].rotation = transform.rotation * restRotations[i];
                stems[i].rotation = Quaternion.AngleAxis(angle, axis) * stems[i].rotation;
            }
        }

        void PrepareFracture()
        {
            bool fromHit = hasImpact && Time.time - hitAt < .5f;
            var push = Vector3.ProjectOnPlane(transform.position - impactPoint, Vector3.up).normalized;
            for (int i = 0; i < StemCount; i++)
            {
                var radial = Vector3.ProjectOnPlane(stems[i].position - transform.position, Vector3.up).normalized;
                var tangent = Vector3.Cross(Vector3.up, radial);
                var direction = radial * .6f + (fromHit ? push * .8f : Vector3.zero)
                    + tangent * Mathf.Lerp(-.2f, .2f, Variation(i, 1));
                fallDirections[i] = direction.sqrMagnitude > .01f ? direction.normalized : radial;
                fallAxes[i] = Vector3.Cross(Vector3.up, fallDirections[i]).normalized;
                fractureRotations[i] = tops[i].rotation;
                stumpRotations[i] = stems[i].rotation;
                float distance = Vector3.ProjectOnPlane(stems[i].position - impactPoint, Vector3.up).magnitude;
                fractureDelays[i] = (fromHit ? Mathf.Clamp01(distance / 4.2f) * .22f : Variation(i, 2) * .22f)
                    + Variation(i, 3) * .055f;
                hingeDurations[i] = Mathf.Lerp(.12f, .18f, Variation(i, 4));
            }
        }

        void AnimateFracture(float age)
        {
            for (int i = 0; i < StemCount; i++)
            {
                float localAge = age - fractureDelays[i];
                float wobble = localAge > 0 ? Mathf.Sin(localAge * 32) * Mathf.Exp(-localAge * 8) * 2 : 0;
                stems[i].rotation = Quaternion.AngleAxis(wobble, fallAxes[i]) * stumpRotations[i];
                if (released[i] || localAge < 0 || !HasFragment(i)) continue;
                // 짧은 반동 후 접합부를 축으로 휘고, 분리된 순간부터 실제 중력과 지면 충돌을 따릅니다.
                float t = Mathf.Clamp01(localAge / hingeDurations[i]);
                float angle = Mathf.Lerp(18, 27, Variation(i, 5)) * t * t - Mathf.Sin(t * Mathf.PI) * 3;
                tops[i].SetPositionAndRotation(stems[i].TransformPoint(topPositions[i]),
                    Quaternion.AngleAxis(angle, fallAxes[i]) * fractureRotations[i]);
                if (t >= 1) ReleaseFragment(i);
            }
        }

        bool HasFragment(int i) => fragmentBodies != null && fragmentColliders != null
            && i < fragmentBodies.Length && i < fragmentColliders.Length
            && fragmentBodies[i] && fragmentColliders[i];

        void ReleaseFragment(int i)
        {
            released[i] = true;
            var position = tops[i].position;
            var rotation = tops[i].rotation;
            tops[i].SetParent(null, true);
            var body = fragmentBodies[i];
            fragmentColliders[i].enabled = true;
            body.isKinematic = false;
            // 부모의 성장 스케일에서 분리될 때 물리 엔진에 남은 이전 자세도 함께 맞춥니다.
            body.position = position;
            body.rotation = rotation;
            // 붙어 있을 때는 부모의 성장·흔들림을 따르고, 분리된 뒤에만 물리 보간을 켭니다.
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.linearVelocity = fallDirections[i] * Mathf.Lerp(.9f, 1.6f, Variation(i, 6))
                + Vector3.up * Mathf.Lerp(.15f, .4f, Variation(i, 7));
            body.angularVelocity = fallAxes[i] * Mathf.Lerp(3.8f, 5.5f, Variation(i, 8))
                + tops[i].up * Mathf.Lerp(-.6f, .6f, Variation(i, 9));
            body.WakeUp();
        }

        void CleanupFragments()
        {
            if (released == null) return;
            // 루트에서 떨어져 나온 조각도 취소·씬 종료·수명 종료 때 함께 정리합니다.
            for (int i = 0; i < released.Length; i++)
            {
                if (!released[i]) continue;
                released[i] = false;
                if (tops[i]) Destroy(tops[i].gameObject);
            }
        }
    }
}
