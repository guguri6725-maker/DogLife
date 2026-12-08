using UnityEngine;

namespace DogLife
{
    // 모터가 없는 솔로 연습 상대용입니다. 충돌체/몸체는 Inspector에서 직접 연결합니다.
    [DisallowMultipleComponent]
    public sealed class ValleyShoveReceiver : MonoBehaviour
    {
        public CombatHealth health;
        public CapsuleCollider capsule;
        public Rigidbody body;
        public LayerMask groundMask = 1 << 8;
        Vector3 direction;
        float distance, elapsed, duration;
        public bool IsPushed { get; private set; }
        public void Push(Vector3 forward, float metres, float seconds)
        {
            if (!isActiveAndEnabled || !health || health.Dead || !capsule || !body || !body.isKinematic) return;
            direction = Vector3.ProjectOnPlane(forward, Vector3.up).normalized;
            distance = Mathf.Max(0, metres); duration = Mathf.Max(.02f, seconds); elapsed = 0;
            IsPushed = true;
        }
        void FixedUpdate()
        {
            if (!IsPushed) return;
            if (!health || health.Dead || !capsule || !body) { IsPushed = false; return; }
            float previous = Mathf.Clamp01(elapsed / duration);
            elapsed += Time.fixedDeltaTime;
            float progress = Mathf.Clamp01(elapsed / duration);
            float step = distance * ((1 - previous) * (1 - previous) - (1 - progress) * (1 - progress));
            var bounds = capsule.bounds;
            bounds.center += body.position - transform.position;
            float radius = Mathf.Max(bounds.extents.x, bounds.extents.z) * .97f;
            // 바닥과 초기 겹침이 생기면 Cast가 가짜 수평 법선을 반환하므로 발끝에는 여유를 둡니다.
            var lower = new Vector3(bounds.center.x, bounds.min.y + radius + .08f, bounds.center.z);
            var upper = new Vector3(bounds.center.x, bounds.max.y - radius, bounds.center.z);
            float allowed = step;
            foreach (var hit in Physics.CapsuleCastAll(lower, upper, radius, direction, step + .035f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                if (hit.transform.IsChildOf(transform) || hit.normal.y > .6f) continue;
                allowed = Mathf.Min(allowed, Mathf.Max(0, hit.distance - .035f));
            }
            var next = body.position + direction * allowed;
            // 작은 지형 높이 변화에 접지하고, 벽에 막힌 남은 거리를 나중에 다시 밀지 않습니다.
            var foot = new Vector3(next.x, bounds.min.y + .6f, next.z);
            if (Physics.Raycast(foot, Vector3.down, out var floor, 1.8f, groundMask, QueryTriggerInteraction.Ignore))
                next.y += floor.point.y - bounds.min.y;
            body.MovePosition(next);
            if (allowed < step - .001f || progress >= 1) IsPushed = false;
        }
        void OnDisable() { IsPushed = false; }
    }
}
