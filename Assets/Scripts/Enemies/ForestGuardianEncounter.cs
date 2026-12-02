using UnityEngine;
using UnityEngine.AI;

namespace DogLife
{
    // 감지·추적·귀환을 한곳에서 결정하고 공격 중에는 NavMesh 이동을 넘겨줍니다.
    [DefaultExecutionOrder(-100)]
    public sealed class ForestGuardianEncounter : MonoBehaviour
    {
        public enum Behaviour { Waiting, Alerted, Chasing, Returning, Dead }
        public NavMeshAgent agent;
        public Animator animator;
        public Transform player, eyes;
        public BoxCollider arena;
        public ForestGuardianTargetSlam slam;
        public ForestGuardianCoreLaser laser;
        public ForestGuardianCharge charge;
        public ForestGuardianRoar roar;
        public ForestGuardianHitResponse hitResponse;
        public ForestGuardianTurning turning;
        [Header("인지와 추적")]
        public float sightDistance = 45, sightAngle = 100, noticeSeconds = .3f, reactionSeconds = .35f;
        public float repathSeconds = .3f, attackDistance = 5.5f, turnDegrees = 25;
        public LayerMask sightObstacles = 1 << 8;
        [Header("지연 추적 · 회전 · 맴돌기 대응")]
        public float trackingDelay = .3f, bodyTurnStart = 18, bodyTurnStop = 8;
        public float orbitRange = 16, orbitSeconds = 2.5f, repositionDistance = 6;
        public Vector3 ObservedPlayerPosition { get; private set; }
        public bool Repositioning { get; private set; }
        public int OrbitResponses { get; private set; }
        public Behaviour State { get; private set; }
        public bool Walking { get; private set; }
        public Vector3 HomePosition => home;
        public bool CanAttack => isActiveAndEnabled && State == Behaviour.Chasing && PlayerInArena
            && !(health && health.Dead) && !(playerHealth && playerHealth.Dead)
            && !(turning && turning.Active) && !Repositioning && Time.time >= settleUntil;
        public bool AttackActive => (slam && slam.IsAttacking) || (laser && laser.Active)
            || (charge && charge.Active) || (roar && roar.Active);
        public bool PlayerInArena => player && Contains(player.position);
        CombatHealth health, playerHealth;
        Vector3 home;
        Quaternion homeRotation;
        float noticed, alertUntil, nextSense, nextPath, turnVelocity;
        float settleUntil, orbitTime, orbitTravel, lastBearing, nextOrbitResponse, repositionUntil;
        int frustratedSteps, sampleCount, sampleWrite;
        bool bodyTurning, bearingValid;
        Vector3 repositionGoal;
        readonly Vector3[] observedPositions = new Vector3[64];
        readonly float[] observedTimes = new float[64];
        float nextSample;
        NavMeshPath repositionPath;
        readonly RaycastHit[] sightHits = new RaycastHit[32];
        static readonly int Idle = Animator.StringToHash("Idle"), Walk = Animator.StringToHash("Heavy Walk");

        void Awake()
        {
            health = GetComponent<CombatHealth>();
            repositionPath = new NavMeshPath();
        }
        void OnEnable() { if (health) health.Damaged += OnDamaged; }
        void Start()
        {
            home = transform.position; homeRotation = transform.rotation;
            if (player) playerHealth = player.GetComponent<CombatHealth>();
            // 자동 회전은 런타임 속성입니다. 경로 이동과 별도로 완만한 회전을 적용합니다.
            if (agent) agent.updateRotation = false;
            State = Behaviour.Waiting;
            ResetObservation();
            StopNavigation();
            if (animator) { animator.speed = 1; animator.Play(Idle, 0, 0); }
        }

        public bool Contains(Vector3 point)
        {
            // 비활성 BoxCollider도 구역 표시로 쓸 수 있도록 로컬 크기로 검사합니다.
            return arena && new Bounds(arena.center, arena.size).Contains(arena.transform.InverseTransformPoint(point));
        }
        public bool CanSeePlayer()
        {
            if (!PlayerInArena || (playerHealth && playerHealth.Dead)) return false;
            var toward = player.position - transform.position;
            if (toward.sqrMagnitude > sightDistance * sightDistance
                || Vector3.Angle(transform.forward, Vector3.ProjectOnPlane(toward, Vector3.up)) > sightAngle * .5f) return false;
            var origin = eyes ? eyes.position : transform.position + Vector3.up * 7;
            var ray = player.position + Vector3.up * .65f - origin;
            int count = Physics.RaycastNonAlloc(origin, ray.normalized, sightHits, ray.magnitude,
                sightObstacles, QueryTriggerInteraction.Ignore);
            if (count == sightHits.Length) return false;
            for (int i = 0; i < count; i++)
                if (!sightHits[i].transform.IsChildOf(transform) && !sightHits[i].transform.IsChildOf(player)) return false;
            return true;
        }
        void OnDamaged(float amount)
        {
            // 방 밖에서 쏜 공격이나 귀환 중 공격은 경계 밖으로 보스를 끌어내지 않습니다.
            if (amount > 0 && State == Behaviour.Waiting && PlayerInArena) Alert();
        }
        bool previousNetworkAttack;
        int lastNetworkTarget;
        public void NotifyAttacker(Transform attacker)
        {
            if(!ValleyNetworkRules.Server || State!=Behaviour.Waiting || !attacker || !Contains(attacker.position))return;
            SetNetworkTarget(attacker); Alert();
        }
        void SelectNetworkTarget()
        {
            bool finished=previousNetworkAttack&&!AttackActive; previousNetworkAttack=AttackActive;
            if(AttackActive) { if(!player)CancelAttacks(); return; }
            bool valid=player&&Contains(player.position)&&playerHealth&&!playerHealth.Dead&&ValleyNetworkRules.Actor(player);
            if(valid && !finished && State!=Behaviour.Waiting)return;
            ValleyNetworkActor best=null;
            foreach(var candidate in ValleyNetworkActor.Players)
            {
                if(!candidate||!candidate.Ready||candidate.Health.Dead||!Contains(candidate.motor.transform.position))continue;
                if(State==Behaviour.Waiting)
                {
                    SetNetworkTarget(candidate.motor.transform);
                    if(CanSeePlayer()){best=candidate;break;}
                    continue;
                }
                if(best==null || (candidate.Object.InputAuthority.PlayerId>lastNetworkTarget &&
                    (best.Object.InputAuthority.PlayerId<=lastNetworkTarget || candidate.Object.InputAuthority.PlayerId<best.Object.InputAuthority.PlayerId)))best=candidate;
            }
            if(best){SetNetworkTarget(best.motor.transform);lastNetworkTarget=best.Object.InputAuthority.PlayerId;}
        }
        void SetNetworkTarget(Transform target)
        {
            if(player==target)return;
            player=target;playerHealth=target?target.GetComponent<CombatHealth>():null;
            if(slam)slam.player=target;
            if(laser)laser.SetNetworkTarget(target);
            if(charge)charge.SetNetworkTarget(target);
            if(roar)roar.SetNetworkTarget(target);
            ResetObservation();ClearOrbit();
        }
        void Alert()
        {
            State = Behaviour.Alerted; alertUntil = Time.time + reactionSeconds; noticed = 0;
            StopNavigation(); SetLocomotion(false);
        }

        void Update()
        {
            if(ValleyNetworkRules.Active)SelectNetworkTarget();
            if (!agent || !animator) return;
            ObservePlayer();
            if (health && health.Dead)
            {
                if (State != Behaviour.Dead) StopForDeath();
                return;
            }
            if ((State == Behaviour.Chasing || State == Behaviour.Alerted)
                && !AttackActive && (!PlayerInArena || (playerHealth && playerHealth.Dead))) BeginReturn();
            if (State == Behaviour.Waiting)
            {
                StopNavigation(); SetLocomotion(false);
                if (Time.time >= nextSense)
                {
                    nextSense = Time.time + .1f;
                    noticed = CanSeePlayer() ? noticed + .1f : 0;
                    if (noticed >= noticeSeconds) Alert();
                }
                return;
            }
            if (State == Behaviour.Alerted)
            {
                if (Time.time < alertUntil) return;
                State = Behaviour.Chasing; nextPath = 0;
            }
            if (AttackActive) { StopNavigation(); return; }
            if (hitResponse && hitResponse.Staggered)
            { if (turning) turning.Cancel(); StopNavigation(); SetLocomotion(false); return; }
            if (!ResumeNavigation()) { SetLocomotion(false); return; }
            ObserveOrbit();
            if (turning && turning.Active)
            {
                StopNavigation(); Walking = false;
                turning.Tick();
                if (!turning.Active)
                {
                    frustratedSteps++; settleUntil = Time.time + .25f;
                    SetLocomotion(false); nextPath = 0;
                }
                return;
            }
            if (Time.time < settleUntil) { StopNavigation(); SetLocomotion(false); return; }
            if (TryOrbitResponse()) return;

            bool returning = State == Behaviour.Returning;
            if (Repositioning && (Time.time >= repositionUntil
                || Vector3.ProjectOnPlane(repositionGoal - transform.position, Vector3.up).magnitude < .7f))
            { Repositioning = false; ClearOrbit(); nextPath = 0; }
            Vector3 goal = returning ? home : Repositioning ? repositionGoal : ObservedPlayerPosition;
            float gap = Vector3.ProjectOnPlane(goal - transform.position, Vector3.up).magnitude;
            float stop = returning ? .15f : Repositioning ? .5f : attackDistance;
            // 정지 경계에 여유를 두어 한 걸음마다 Walk/Idle이 교대로 켜지지 않게 합니다.
            bool close = gap <= stop + (!returning && !Repositioning && agent.isStopped ? .65f : 0);
            if (close)
            {
                StopNavigation();
                bool rotating = FaceStationary(returning ? homeRotation * Vector3.forward : goal - transform.position, returning);
                if (!(turning && turning.Active)) SetLocomotion(false);
                if (returning && !rotating)
                {
                    State = Behaviour.Waiting; noticed = 0; nextSense = Time.time + .5f;
                    SetLocomotion(false);
                }
                return;
            }
            agent.stoppingDistance = stop;
            if (Time.time >= nextPath)
            {
                nextPath = Time.time + repathSeconds;
                // 유효한 가장 가까운 지점을 목적지로 삼고, 경로가 잠깐 끊겨도 방 안에서는 기다립니다.
                var filter = new NavMeshQueryFilter { agentTypeID = agent.agentTypeID, areaMask = agent.areaMask };
                if (NavMesh.SamplePosition(goal, out var sample, 3, filter) && Contains(sample.position))
                { agent.isStopped = false; agent.SetDestination(sample.position); }
                else StopNavigation();
            }
            if (agent.hasPath)
            {
                var heading = Vector3.ProjectOnPlane(agent.steeringTarget - transform.position, Vector3.up);
                // 뒤쪽으로 새 경로가 생기면 먼저 돌아선 뒤 앞으로 걸어갑니다.
                if (Vector3.Angle(transform.forward, heading) > 45)
                {
                    StopNavigation(); FaceStationary(heading, returning);
                    if (!(turning && turning.Active)) SetLocomotion(false);
                    return;
                }
                agent.isStopped = false;
                float error = Vector3.Angle(transform.forward, heading);
                if (error > bodyTurnStart) bodyTurning = true;
                if (error < bodyTurnStop) bodyTurning = false;
                if (bodyTurning) Turn(heading);
            }
            SetLocomotion(agent.velocity.sqrMagnitude > .01f);
        }

        bool FaceStationary(Vector3 direction, bool returning)
        {
            float error = Vector3.Angle(transform.forward, Vector3.ProjectOnPlane(direction, Vector3.up));
            if (error > (returning ? 2 : bodyTurnStart)) bodyTurning = true;
            if (error <= (returning ? 1 : bodyTurnStop)) bodyTurning = false;
            if (!bodyTurning) return false;
            SetLocomotion(false); turnVelocity = 0;
            // 걷다가 방향을 바꿀 때는 먼저 정지 자세로 체중을 옮겨 든 발이 공중에 남지 않게 합니다.
            if (animator.IsInTransition(0) || animator.GetCurrentAnimatorStateInfo(0).shortNameHash != Idle)
            { settleUntil = Time.time + .3f; return true; }
            // 발걸음이 끝날 때까지 방향을 고정하므로 좌우로 급히 꺾어도 다리가 뒤틀리지 않습니다.
            return turning && turning.Begin(direction);
        }
        void ResetObservation()
        {
            sampleCount = sampleWrite = 0; nextSample = 0;
            ObservedPlayerPosition = player ? player.position : transform.position;
        }
        void ObservePlayer()
        {
            if (!player) return;
            // 방향 변경 때 타이머를 다시 시작하지 않고, 시간순 위치 기록에서 0.3초 전을 읽습니다.
            if (Time.time >= nextSample)
            {
                nextSample = Time.time + .025f;
                observedPositions[sampleWrite] = player.position; observedTimes[sampleWrite] = Time.time;
                sampleWrite = (sampleWrite + 1) % observedPositions.Length;
                sampleCount = Mathf.Min(sampleCount + 1, observedPositions.Length);
            }
            float at = Time.time - trackingDelay;
            int oldest = (sampleWrite - sampleCount + observedPositions.Length) % observedPositions.Length;
            ObservedPlayerPosition = observedPositions[oldest];
            for (int i = 1; i < sampleCount; i++)
            {
                int previous = (oldest + i - 1) % observedPositions.Length;
                int current = (oldest + i) % observedPositions.Length;
                ObservedPlayerPosition = Vector3.Lerp(observedPositions[previous], observedPositions[current],
                    Mathf.InverseLerp(observedTimes[previous], observedTimes[current], at));
                if (observedTimes[current] >= at) break;
            }
        }
        void ObserveOrbit()
        {
            if (State != Behaviour.Chasing || Repositioning || !player) { ClearOrbit(); return; }
            var offset = Vector3.ProjectOnPlane(player.position - transform.position, Vector3.up);
            float angle = Vector3.Angle(transform.forward, offset);
            if (offset.magnitude > orbitRange || angle < 30) { ClearOrbit(); return; }
            float bearing = Mathf.Atan2(offset.x, offset.z) * Mathf.Rad2Deg;
            if (bearingValid) orbitTravel += Mathf.Abs(Mathf.DeltaAngle(lastBearing, bearing));
            lastBearing = bearing; bearingValid = true; orbitTime += Time.deltaTime;
        }
        void ClearOrbit() { orbitTime = orbitTravel = 0; frustratedSteps = 0; bearingValid = false; }
        bool TryOrbitResponse()
        {
            if (State != Behaviour.Chasing || Repositioning || Time.time < nextOrbitResponse
                || frustratedSteps < 2 || orbitTime < orbitSeconds || orbitTravel < 70) return false;
            // 현재 공격·노출을 취소하지 않으며, 포효의 원래 예고와 재사용 대기시간을 지킵니다.
            nextOrbitResponse = Time.time + 7;
            ClearOrbit();
            if (roar && roar.ReadyForOrbitResponse && roar.TryBegin()) { OrbitResponses++; return true; }
            if (!FindReposition(out repositionGoal)) return false;
            OrbitResponses++; Repositioning = true; repositionUntil = Time.time + 14;
            StopNavigation(); nextPath = 0; return true;
        }
        bool FindReposition(out Vector3 destination)
        {
            destination = transform.position;
            var filter = new NavMeshQueryFilter { agentTypeID = agent.agentTypeID, areaMask = agent.areaMask };
            var center = arena.transform.TransformPoint(arena.center);
            var inward = Vector3.ProjectOnPlane(center - transform.position, Vector3.up).normalized;
            var away = Vector3.ProjectOnPlane(transform.position - player.position, Vector3.up).normalized;
            var preferred = (inward + away).normalized;
            if (preferred.sqrMagnitude < .1f) preferred = transform.forward;
            float best = float.NegativeInfinity;
            for (int i = 0; i < 8; i++)
            {
                var p = transform.position + Quaternion.AngleAxis(i * 45, Vector3.up) * preferred * repositionDistance;
                if (!NavMesh.SamplePosition(p, out var sample, 1, filter) || !Contains(sample.position)) continue;
                var local = arena.transform.InverseTransformPoint(sample.position) - arena.center;
                if (Mathf.Abs(local.x) > arena.size.x * .5f - 10 || Mathf.Abs(local.z) > arena.size.z * .5f - 10) continue;
                if (!NavMesh.CalculatePath(transform.position, sample.position, filter, repositionPath)
                    || repositionPath.status != NavMeshPathStatus.PathComplete) continue;
                var corners = repositionPath.corners;
                float length = 0;
                for (int k = 1; k < corners.Length; k++) length += Vector3.Distance(corners[k - 1], corners[k]);
                if (length > repositionDistance * 1.7f) continue;
                // 안전한 후보 중에서 큰 U턴 없이 거리를 벌릴 수 있는 곳을 우선합니다.
                float turnCost = Vector3.Angle(transform.forward, Vector3.ProjectOnPlane(sample.position - transform.position, Vector3.up));
                float score = Vector3.Distance(sample.position, player.position) - .15f * Vector3.Distance(sample.position, center) - .025f * turnCost;
                if (score <= best) continue;
                best = score; destination = sample.position;
            }
            return best > float.NegativeInfinity;
        }

        bool Turn(Vector3 direction)
        {
            direction.y = 0;
            if (direction.sqrMagnitude < .01f) return false;
            float desired = Quaternion.LookRotation(direction).eulerAngles.y;
            float error = Mathf.DeltaAngle(transform.eulerAngles.y, desired);
            if (Mathf.Abs(error) < 1) { turnVelocity = 0; return false; }
            float yaw = Mathf.SmoothDampAngle(transform.eulerAngles.y, desired, ref turnVelocity, .3f, turnDegrees);
            transform.rotation = Quaternion.Euler(0, yaw, 0);
            return true;
        }
        void StopNavigation()
        {
            if (!agent || !agent.isActiveAndEnabled || !agent.isOnNavMesh) return;
            agent.isStopped = true;
            if (agent.hasPath) agent.ResetPath();
            agent.velocity = Vector3.zero;
        }
        bool ResumeNavigation()
        {
            if (!agent.isActiveAndEnabled) return false;
            if (!agent.isOnNavMesh || !agent.updatePosition)
            {
                var filter = new NavMeshQueryFilter { agentTypeID = agent.agentTypeID, areaMask = agent.areaMask };
                if (!NavMesh.SamplePosition(transform.position, out var sample, 3, filter)
                    || !agent.Warp(sample.position)) return false;
                agent.updatePosition = true; nextPath = 0;
            }
            return true;
        }
        public void BeginAttack()
        {
            if (turning) { turning.RestoreHead(); turning.Cancel(); }
            ClearOrbit(); bodyTurning = false;
            StopNavigation(); Walking = false; turnVelocity = 0;
            if (agent) agent.updatePosition = false;
            animator.speed = 1;
        }
        public void ResumeLocomotion() { SetLocomotion(false); nextPath = 0; settleUntil = Time.time + .3f; }
        void SetLocomotion(bool walking)
        {
            Walking = walking;
            if (!animator || AttackActive) return;
            animator.speed = 1;
            int desired = walking ? Walk : Idle;
            var state = animator.IsInTransition(0) ? animator.GetNextAnimatorStateInfo(0) : animator.GetCurrentAnimatorStateInfo(0);
            if (state.shortNameHash != desired) animator.CrossFadeInFixedTime(desired, .3f, 0, 0);
        }
        void BeginReturn()
        {
            State = Behaviour.Returning; noticed = 0; nextPath = 0; turnVelocity = 0;
            Repositioning = false; bodyTurning = false; ClearOrbit();
            if (turning) turning.Cancel();
            CancelAttacks(); StopNavigation(); SetLocomotion(false);
        }
        void CancelAttacks()
        {
            if (slam) slam.CancelAttack();
            if (laser) laser.CancelAttack();
            if (charge) charge.CancelAttack();
            if (roar) roar.CancelAttack();
        }
        // 사망 자세를 캡처한 뒤 호출하여 공격·추적이 시체 자세를 덮어쓰지 않게 합니다.
        public void StopForDeath()
        {
            State = Behaviour.Dead; Repositioning = false; bodyTurning = false;
            if (turning) turning.Cancel();
            CancelAttacks(); StopNavigation(); Walking = false;
            if (agent) agent.enabled = false;
            if (animator) animator.speed = 0;
        }
        void LateUpdate()
        {
            // 돌진이 루트를 직접 옮기는 동안 Agent의 내부 위치도 함께 따라갑니다.
            if (agent && agent.isActiveAndEnabled && agent.isOnNavMesh && !agent.updatePosition)
                agent.nextPosition = transform.position;
        }
        void OnDisable()
        {
            if (health) health.Damaged -= OnDamaged;
            if (turning) turning.Cancel();
            StopNavigation(); Walking = false;
        }
    }
}
