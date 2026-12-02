using UnityEngine;

namespace DogLife
{
    // 실제 팔 길이 안의 목표만 공격하고, 내려찍기 직전 목표점을 고정합니다.
    [DefaultExecutionOrder(200)]
    public sealed class ForestGuardianTargetSlam : MonoBehaviour
    {
        public Animator animator;
        public Transform player, upperArm, lowerArm, hand;
        public ForestGuardianFootfall footfall;
        public ForestGuardianCoreLaser coreLaser;
        public ForestGuardianCharge charge;
        public ForestGuardianRoar roar;
        public ForestGuardianEncounter encounter;
        public int CompletedAttacks { get; private set; }
        public Vector3 authoredContact = new Vector3(1.48f, .48f, 1.055f);
        public float handGroundOffset = .38f;
        public float cooldown = 2f;
        public float turnSpeed = 70f;
        public float lockTime = 1.1f;
        public bool IsAttacking { get; private set; }
        public Vector3 AimPoint { get; private set; }
        public bool CanStagger => (!coreLaser || !coreLaser.Active) && (!charge || !charge.Active) && (!roar || !roar.Active) && (!IsAttacking || elapsed >= 2.2f);
        float suspendedUntil;
        public void SuspendUntil(float until) { suspendedUntil = Mathf.Max(suspendedUntil, until); }
        float upperLength, lowerLength, nextAttack, elapsed;
        bool impacted;
        readonly RaycastHit[] hits = new RaycastHit[24];

        void Start()
        {
            if (!upperArm || !lowerArm || !hand) { enabled = false; return; }
            upperLength = Vector3.Distance(upperArm.position, lowerArm.position);
            lowerLength = Vector3.Distance(lowerArm.position, hand.position);
        }

        Vector3 GroundPoint(Vector3 p)
        {
            float nearest = float.PositiveInfinity;
            Vector3 ground = p;
            int count = Physics.RaycastNonAlloc(p + Vector3.up * 5, Vector3.down, hits, 15,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var h = hits[i];
                if (h.transform.IsChildOf(transform) || h.transform.IsChildOf(player)
                    || h.normal.y < .45f || h.distance >= nearest) continue;
                nearest = h.distance; ground = h.point;
            }
            return ground + Vector3.up * (handGroundOffset * transform.lossyScale.y);
        }

        public bool WithinReach(Vector3 target)
        {
            // 접지 때 몸통이 낮아지는 만큼을 포함해, 팔이 늘어나지 않는 범위를 계산합니다.
            var shoulder = upperArm.position - Vector3.up * (.30f * transform.lossyScale.y);
            return Vector3.Distance(shoulder, target) <= (upperLength + lowerLength) * .98f;
        }

        void Update()
        {
            if (!player || !animator) return;
            if (encounter && !encounter.CanAttack && !IsAttacking) return;
            if (coreLaser && coreLaser.Active) return;
            if (charge && charge.Active) return;
            if (roar && roar.Active) return;
            if (Time.time < suspendedUntil) return;
            if (IsAttacking)
            {
                elapsed += Time.deltaTime;
                if (elapsed < lockTime)
                {
                    var candidate = GroundPoint(player.position);
                    if (WithinReach(candidate)) AimPoint = candidate;
                }
                if (elapsed >= 2.8f)
                {
                    IsAttacking = false;
                    CompletedAttacks++;
                    nextAttack = Time.time + cooldown;
                    if (encounter) encounter.ResumeLocomotion();
                    else animator.CrossFadeInFixedTime("Heavy Walk", .2f, 0, 0);
                }
                return;
            }
            var direction = Vector3.ProjectOnPlane(player.position - transform.position, Vector3.up);
            if (direction.sqrMagnitude > Mathf.Pow(upperLength + lowerLength + 5, 2)
                || direction.sqrMagnitude < .01f) return;
            // 준비 중에만 몸을 돌리고 공격이 시작되면 발밑이 미끄러지지 않게 회전을 멈춥니다.
            var rotation = Quaternion.LookRotation(direction);
            if (!encounter) transform.rotation = Quaternion.RotateTowards(transform.rotation, rotation, turnSpeed * Time.deltaTime);
            var point = GroundPoint(player.position);
            // 몸 회전의 여유 각도 안에 있는 목표도 팔이 닿으면 공격해 멈춰 서지 않게 합니다.
            float aimTolerance = encounter ? Mathf.Max(12, encounter.bodyTurnStart) : 12;
            if (Time.time < nextAttack || Quaternion.Angle(transform.rotation, rotation) > aimTolerance || !WithinReach(point)) return;
            if (encounter) encounter.BeginAttack();
            AimPoint = point; elapsed = 0; impacted = false; IsAttacking = true;
            animator.CrossFadeInFixedTime("Front Slam", .15f, 0, 0);
        }

        void LateUpdate()
        {
            if (!IsAttacking || !hand) return;
            float weight = Mathf.SmoothStep(0, 1, elapsed / .55f)
                * (1 - Mathf.SmoothStep(0, 1, (elapsed - 2.2f) / .6f));
            var goal = hand.position + (AimPoint - transform.TransformPoint(authoredContact)) * weight;
            SolveArm(goal);
            // IK가 목표 지면에 도달한 뒤 효과를 한 번만 실행합니다.
            if (!impacted && elapsed >= 1.55f)
            {
                impacted = true;
                if (footfall) footfall.Land(0);
                if(ValleyNetworkRules.Server)
                    foreach(var actor in ValleyNetworkActor.Players)
                        if(actor && !actor.Health.Dead && Vector3.ProjectOnPlane(actor.motor.transform.position-AimPoint,Vector3.up).sqrMagnitude<2.6f*2.6f && Mathf.Abs(actor.motor.transform.position.y-AimPoint.y)<2)actor.Health.Damage(1);
            }
        }

        void SolveArm(Vector3 goal)
        {
            Vector3 shoulder = upperArm.position, elbow = lowerArm.position;
            Vector3 direction = goal - shoulder;
            float distance = Mathf.Clamp(direction.magnitude, Mathf.Abs(upperLength - lowerLength) + .01f,
                upperLength + lowerLength - .01f);
            direction = direction.sqrMagnitude > .0001f ? direction.normalized : transform.forward;
            goal = shoulder + direction * distance;
            Vector3 bend = Vector3.ProjectOnPlane(elbow - shoulder, direction).normalized;
            if (bend.sqrMagnitude < .01f) bend = Vector3.ProjectOnPlane(transform.right, direction).normalized;
            float along = (upperLength * upperLength - lowerLength * lowerLength + distance * distance) / (2 * distance);
            Vector3 desiredElbow = shoulder + direction * along
                + bend * Mathf.Sqrt(Mathf.Max(0, upperLength * upperLength - along * along));
            Quaternion wrist = hand.rotation;
            upperArm.rotation = Quaternion.FromToRotation(elbow - shoulder, desiredElbow - shoulder) * upperArm.rotation;
            lowerArm.rotation = Quaternion.FromToRotation(hand.position - lowerArm.position,
                goal - lowerArm.position) * lowerArm.rotation;
            hand.rotation = wrist;
        }

        public void CancelAttack()
        {
            // 방을 벗어나면 예정된 접촉 효과까지 취소하고 대기 자세로 돌아갑니다.
            if (!IsAttacking) return;
            IsAttacking = false; impacted = true; nextAttack = Time.time + cooldown;
            if (encounter) encounter.ResumeLocomotion();
        }
        void OnDisable() { IsAttacking = false; }
    }
}
