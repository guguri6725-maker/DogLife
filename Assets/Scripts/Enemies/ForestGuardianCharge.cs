using UnityEngine;

namespace DogLife
{
    // 네 다리의 실제 길이를 유지하면서 접지한 앞손으로 몸을 두 번 당기는 돌진입니다.
    [DefaultExecutionOrder(150)]
    public sealed class ForestGuardianCharge : MonoBehaviour
    {
        public enum Phase { Idle, Preparing, FirstPull, SecondPull, Braking, Recovering }
        public Animator animator;
        public Transform player, body;
        public Transform[] limbBones = new Transform[12];
        public ForestGuardianTargetSlam slam;
        public ForestGuardianCoreLaser coreLaser;
        public ForestGuardianRoar roar;
        public ForestGuardianEncounter encounter;
        public ForestGuardianFootfall footfall;
        public BoxCollider arena;
        public LineRenderer warning, leftScrape, rightScrape;
        public LayerMask groundMask = 1 << 8;
        [Header("시간과 거리")]
        [Min(.5f)] public float preparationSeconds = 1.2f;
        [Min(.2f)] public float pullSeconds = .9f, brakingSeconds = .75f;
        [Min(.8f)] public float recoverySeconds = 2f;
        public float firstDelay = 8f, cooldown = 13f;
        public float minimumRange = 12f, maximumRange = 30f, maximumTravel = 13f;
        public float laneWidth = 9.6f, bodyLowering = 2.1f;
        public float frontPivotHeight = 1.45f, hindPivotHeight = .95f;
        public float aimTurnSpeed = 55f, lockLeadSeconds = .4f;
        public Phase State { get; private set; }
        public bool Active => State != Phase.Idle;
        public float PhaseTime => elapsed;
        public Vector3 LockedDirection => heading;
        public float Travelled => travelled;
        public bool HitWall { get; private set; }
        public int CompletedCharges { get; private set; }
        public int DamageContacts { get; private set; }
        public float MaximumFootError { get; private set; }

        readonly System.Collections.Generic.HashSet<CombatHealth> networkContacts=new System.Collections.Generic.HashSet<CombatHealth>();
        CombatHealth health, playerHealth;
        PlayerMotor playerMotor;
        ForestGuardianHitResponse hitResponse;
        Transform[] poseBones;
        Vector3[] positions;
        Quaternion[] rotations;
        readonly Vector3[] footLocal = new Vector3[4], brakeFeet = new Vector3[4], recoverFeet = new Vector3[4];
        readonly Quaternion[] wristLocal = new Quaternion[4];
        readonly float[] upperLength = new float[4], lowerLength = new float[4];
        readonly RaycastHit[] hits = new RaycastHit[128];
        readonly Collider[] contacts = new Collider[64];
        readonly Vector3[][] scrapePoints = { new Vector3[48], new Vector3[48] };
        readonly int[] scrapeCounts = new int[2];
        MaterialPropertyBlock warningBlock;
        Vector3 origin, heading, previousRoot;
        float elapsed, nextCharge, distance, travelled, animatorSpeed, rootGroundOffset, brakeStart, brakeTravel, nextScrape;
        bool locked, contactedPlayer, plannedWall;
        float suspendedUntil;
        // 다른 패턴의 회복 동작이 끝나기 전에는 돌진을 시작하지 않습니다.
        public void SuspendUntil(float until) { suspendedUntil = Mathf.Max(suspendedUntil, until); }

        void Awake()
        {
            health = GetComponent<CombatHealth>();
            hitResponse = GetComponent<ForestGuardianHitResponse>();
            warningBlock = new MaterialPropertyBlock();
            HideVisuals();
        }
        void Start()
        {
            if (player) { playerHealth = player.GetComponent<CombatHealth>(); playerMotor = player.GetComponent<PlayerMotor>(); }
            nextCharge = Time.time + firstDelay;
        }

        public void SetNetworkTarget(Transform target)
        { player=target;playerHealth=target?target.GetComponent<CombatHealth>():null;playerMotor=target?target.GetComponent<PlayerMotor>():null;}
        public bool TryBegin()
        {
            networkContacts.Clear();
            if (encounter && !encounter.CanAttack) return false;
            if (!isActiveAndEnabled || Active || !player || !body || !animator || !slam || slam.IsAttacking
                || (roar && roar.Active) || Time.time < suspendedUntil
                || (coreLaser && (coreLaser.Active || !coreLaser.ReadyForOtherPattern))
                || (hitResponse && hitResponse.Staggered) || (health && health.Dead)
                || (playerHealth && playerHealth.Dead) || !InsideArena(player.position, 0)) return false;
            if (limbBones == null || limbBones.Length != 12) return false;
            foreach (var bone in limbBones) if (!bone) return false;
            var toward = Vector3.ProjectOnPlane(player.position - transform.position, Vector3.up);
            if (toward.magnitude < minimumRange || toward.magnitude > maximumRange
                || Vector3.Angle(transform.forward, toward) > 35) return false;
            origin = transform.position; heading = transform.forward;
            Vector3 ground;
            if (!Ground(origin, out ground)) return false;
            rootGroundOffset = origin.y - ground.y;
            distance = TravelLimit(Mathf.Min(maximumTravel, toward.magnitude - 4.5f), out plannedWall);
            if (distance < 5) return false;
            if (encounter) encounter.BeginAttack();
            poseBones = body.GetComponentsInChildren<Transform>();
            positions = new Vector3[poseBones.Length]; rotations = new Quaternion[poseBones.Length];
            for (int i = 0; i < poseBones.Length; i++)
            { positions[i] = poseBones[i].localPosition; rotations[i] = poseBones[i].localRotation; }
            for (int i = 0; i < 4; i++)
            {
                int k = i * 3;
                footLocal[i] = Quaternion.Inverse(transform.rotation) * (limbBones[k + 2].position - origin);
                wristLocal[i] = Quaternion.Inverse(transform.rotation) * limbBones[k + 2].rotation;
                upperLength[i] = Vector3.Distance(limbBones[k].position, limbBones[k + 1].position);
                lowerLength[i] = Vector3.Distance(limbBones[k + 1].position, limbBones[k + 2].position);
            }
            animatorSpeed = animator.speed; animator.speed = 0;
            State = Phase.Preparing; elapsed = travelled = 0;
            locked = contactedPlayer = HitWall = false;
            DamageContacts = 0; MaximumFootError = 0;
            scrapeCounts[0] = scrapeCounts[1] = 0;
            previousRoot = origin;
            return true;
        }

        void Update()
        {
            if (!player || (health && health.Dead) || (playerHealth && playerHealth.Dead && !ValleyNetworkRules.Active))
            { if (Active) Finish(); return; }
            if (!Active)
            {
                if (encounter && !encounter.CanAttack) return;
                if (Time.time < nextCharge || Time.time < suspendedUntil || (roar && roar.Active)
                    || (slam && slam.IsAttacking) || (coreLaser && coreLaser.Active)
                    || (hitResponse && hitResponse.Staggered)) return;
                var toward = Vector3.ProjectOnPlane(player.position - transform.position, Vector3.up);
                if (toward.magnitude < minimumRange || toward.magnitude > maximumRange || !InsideArena(player.position, 0)) return;
                // 일반 추적 때의 몸 회전은 Encounter만 담당합니다.
                if (!encounter) transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(toward), aimTurnSpeed * Time.deltaTime);
                TryBegin(); return;
            }
            elapsed += Time.deltaTime;
            if (State == Phase.Preparing)
            {
                if (!locked)
                {
                    var wanted = Vector3.ProjectOnPlane(player.position - origin, Vector3.up);
                    if (wanted.sqrMagnitude > .1f)
                        transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(wanted), aimTurnSpeed * Time.deltaTime);
                    heading = transform.forward;
                    distance = TravelLimit(Mathf.Min(maximumTravel, wanted.magnitude - 4.5f), out plannedWall);
                    locked = elapsed >= preparationSeconds - lockLeadSeconds;
                }
                if (elapsed >= preparationSeconds)
                {
                    if (distance < 2) { BeginRecovery(); return; }
                    Enter(Phase.FirstPull);
                }
            }
            else if (State == Phase.FirstPull || State == Phase.SecondPull)
            {
                float start = State == Phase.FirstPull ? 0 : distance * .44f;
                // 두 번의 당김 사이 속도를 이어 주고 제동 시작 속도와도 일치시킵니다.
                float t = Mathf.Clamp01(elapsed / pullSeconds);
                float slope = 3 * .12f * pullSeconds / (.44f * brakingSeconds);
                float curve = -2 * t * t * t + 3 * t * t + (t * t * t - t * t) * slope;
                if (State == Phase.SecondPull) curve += (t * t * t - 2 * t * t + t) * slope;
                MoveTo(start + distance * .44f * curve);
                if (State == Phase.Braking) return;
                if (elapsed >= pullSeconds)
                { if (State == Phase.FirstPull) Enter(Phase.SecondPull); else BeginBrake(false); }
            }
            else if (State == Phase.Braking)
            {
                // 0으로 수렴하는 속도로 미끄러져 멈추며, 벽에 막힌 경우에는 전진하지 않습니다.
                float u = Mathf.Clamp01(elapsed / brakingSeconds);
                MoveTo(brakeStart + brakeTravel * (1 - Mathf.Pow(1 - u, 3)));
                if (elapsed >= brakingSeconds) BeginRecovery();
            }
            else if (elapsed >= recoverySeconds + (HitWall ? .7f : 0)) Finish();
        }

        void Enter(Phase phase)
        {
            State = phase; elapsed = 0;
            // 접지 효과는 자세가 갱신된 LateUpdate에서 한 번만 발생합니다.
            pendingContact = phase == Phase.FirstPull ? 0 : phase == Phase.SecondPull ? 1 : -1;
        }
        int pendingContact = -1;
        void BeginBrake(bool hitWall)
        {
            HitWall |= hitWall || plannedWall;
            brakeStart = travelled; brakeTravel = hitWall ? 0 : Mathf.Max(0, distance - travelled);
            for (int i = 0; i < 4; i++) brakeFeet[i] = limbBones[i * 3 + 2].position;
            Enter(Phase.Braking); nextScrape = 0;
        }
        void BeginRecovery()
        {
            for (int i = 0; i < 4; i++) recoverFeet[i] = limbBones[i * 3 + 2].position;
            Enter(Phase.Recovering);
        }

        void MoveTo(float target)
        {
            float step = Mathf.Max(0, target - travelled);
            if (step <= .0001f) return;
            bool obstacle;
            float allowed = ObstacleDistance(transform.position, step, out obstacle);
            var candidate = transform.position + heading * allowed;
            Vector3 ground;
            if (!InsideArena(candidate, 7) || !Ground(candidate, out ground)
                || Mathf.Abs(ground.y + rootGroundOffset - transform.position.y) > .7f)
            { if (State != Phase.Braking) BeginBrake(true); else brakeTravel = travelled - brakeStart; return; }
            previousRoot = transform.position;
            candidate.y = ground.y + rootGroundOffset;
            transform.position = candidate; travelled += allowed;
            if (allowed > .0001f) DamageSweep(previousRoot, candidate);
            if (obstacle)
            { if (State != Phase.Braking) BeginBrake(true); else { HitWall = true; brakeTravel = travelled - brakeStart; } }
        }

        void DamageSweep(Vector3 from, Vector3 to)
        {
            if (!ValleyNetworkRules.Active && (contactedPlayer || !playerHealth)) return;
            // 한 프레임 사이 이동 구간까지 검사하여 낮은 프레임에서도 판정이 빠지지 않습니다.
            float advance = Vector3.Distance(from, to);
            var center = (from + to) * .5f + heading * 1.4f + Vector3.up * 2.8f;
            int n = Physics.OverlapBoxNonAlloc(center, new Vector3(laneWidth * .5f, 2.8f, 4.7f + advance * .5f),
                contacts, Quaternion.LookRotation(heading), Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                if(ValleyNetworkRules.Server)
                {
                    var target=contacts[i].GetComponentInParent<CombatHealth>();
                    if(target&&target.player&&!target.Dead&&networkContacts.Add(target)){target.Damage(1);DamageContacts++;}
                    continue;
                }
                if (!contacts[i].transform.IsChildOf(player)) continue;
                // 대시로 처음 접촉을 피했다면 같은 돌진의 뒷부분에 다시 맞지 않습니다.
                contactedPlayer = true; DamageContacts++;
                float before = playerHealth.Current;
                playerHealth.Damage(1);
                if (playerHealth.Current < before && playerMotor)
                {
                    var away = Vector3.ProjectOnPlane(player.position - transform.position, Vector3.up);
                    playerMotor.ApplyKnockback((away.normalized + heading).normalized, 7, .8f, .24f);
                }
                break;
            }
        }

        void LateUpdate()
        {
            if (!Active) return;
            RestorePose();
            float weight = State == Phase.Preparing ? Smooth(elapsed / preparationSeconds) : 1;
            float stand = State == Phase.Recovering ? Smooth((elapsed - RecoveryDuration + .85f) / .85f) : 0;
            float roll = State == Phase.FirstPull ? 2.5f * Mathf.Sin(Mathf.PI * Mathf.Clamp01(elapsed / pullSeconds))
                : State == Phase.SecondPull ? -2.5f * Mathf.Sin(Mathf.PI * Mathf.Clamp01(elapsed / pullSeconds)) : 0;
            body.position -= Vector3.up * bodyLowering * weight * (1 - stand);
            // 벽에 닿으면 접지점을 유지한 채 어깨만 짧게 뒤로 받아 무게를 표현합니다.
            float recoil = HitWall && State == Phase.Braking
                ? Mathf.Sin(Mathf.PI * Mathf.Clamp01(elapsed / brakingSeconds)) * Mathf.Exp(-elapsed * 3) : 0;
            body.position -= heading * (.3f * recoil);
            body.rotation = Quaternion.AngleAxis(7 * weight * (1 - stand) - 8 * recoil, transform.right)
                * Quaternion.AngleAxis(roll, heading) * body.rotation;
            for (int i = 0; i < 4; i++) SolveLimb(i, FootGoal(i, weight, stand));
            DrawWarning();
            if (pendingContact >= 0)
            { if (footfall) footfall.Land(pendingContact, false); pendingContact = -1; }
            if (State == Phase.Braking && Time.time >= nextScrape)
            {
                nextScrape = Time.time + .07f;
                for (int i = 0; i < 2; i++)
                {
                    if (footfall) footfall.Drag(i);
                    Vector3 p;
                    if (Ground(limbBones[i * 3 + 2].position, out p)) AddScrape(i, p + Vector3.up * .075f);
                }
            }
            float alpha = State == Phase.Recovering ? 1 - Mathf.Clamp01(elapsed / RecoveryDuration) : 1;
            if (leftScrape) leftScrape.startColor = leftScrape.endColor = new Color(1, 1, 1, alpha);
            if (rightScrape) rightScrape.startColor = rightScrape.endColor = new Color(1, 1, 1, alpha);
        }
        float RecoveryDuration => recoverySeconds + (HitWall ? .7f : 0);

        Vector3 FootGoal(int i, float weight, float stand)
        {
            Vector3 rest = origin + transform.rotation * footLocal[i];
            float stride = distance * .44f, advance = 0, lift = 0;
            if (State == Phase.Preparing)
            {
                float t = Smooth(elapsed / preparationSeconds);
                advance = i == 0 ? stride * .58f * t : i == 1 ? .65f * t : 0;
                lift = i < 2 ? .75f * Mathf.Sin(Mathf.PI * t) : 0;
            }
            else if (State == Phase.FirstPull || State == Phase.SecondPull)
            {
                bool first = State == Phase.FirstPull;
                float t = Mathf.Clamp01(elapsed / pullSeconds);
                if (i == 0)
                {
                    float s = Smooth((t - .12f) / .78f);
                    advance = first ? stride * .58f : Mathf.Lerp(stride * .58f, stride * 2 + distance * .12f, s);
                    lift = first ? 0 : 1.1f * Mathf.Sin(Mathf.PI * s);
                }
                else if (i == 1)
                {
                    float s = Smooth((t - .12f) / .78f);
                    advance = first ? Mathf.Lerp(.65f, stride * 1.58f, s) : stride * 1.58f;
                    lift = first ? 1.1f * Mathf.Sin(Mathf.PI * s) : 0;
                }
                else
                {
                    float s = Smooth((t - (i == 2 ? .12f : .24f)) / (i == 2 ? .78f : .74f));
                    advance = (first ? 0 : stride) + stride * s;
                    lift = .55f * Mathf.Sin(Mathf.PI * s);
                }
            }
            else if (State == Phase.Braking)
            {
                float offset = travelled - brakeStart;
                var p = brakeFeet[i] + heading * offset * (i < 2 ? .42f : 1);
                if (i < 2) p += transform.right * (i == 0 ? 1 : -1) * .35f * Smooth(elapsed / brakingSeconds);
                return ProjectFoot(p, i);
            }
            else if (State == Phase.Recovering)
            {
                var end = transform.position + transform.rotation * footLocal[i];
                // 회복의 끝에서만 발을 다시 짚고 걷기 자세로 부드럽게 연결합니다.
                return Vector3.Lerp(recoverFeet[i], end, stand) + Vector3.up * (.25f * Mathf.Sin(Mathf.PI * stand));
            }
            return Vector3.Lerp(rest, ProjectFoot(rest + heading * advance, i) + Vector3.up * lift, weight);
        }
        Vector3 ProjectFoot(Vector3 p, int index)
        {
            Vector3 ground;
            if (Ground(p, out ground)) p.y = ground.y + (index < 2 ? frontPivotHeight : hindPivotHeight);
            return p;
        }
        void SolveLimb(int i, Vector3 target)
        {
            int k = i * 3; var upper = limbBones[k]; var lower = limbBones[k + 1]; var end = limbBones[k + 2];
            var shoulder = upper.position; var elbow = lower.position; var v = target - shoulder;
            float a = upperLength[i], b = lowerLength[i];
            float d = Mathf.Clamp(v.magnitude, Mathf.Abs(a - b) + .01f, a + b - .01f);
            var axis = v.sqrMagnitude > .00001f ? v.normalized : Vector3.down;
            var bend = Vector3.ProjectOnPlane(elbow - shoulder, axis).normalized;
            if (bend.sqrMagnitude < .01f) bend = transform.right * (i % 2 == 0 ? 1 : -1);
            float along = (a * a - b * b + d * d) / (2 * d);
            var joint = shoulder + axis * along + bend * Mathf.Sqrt(Mathf.Max(0, a * a - along * along));
            upper.rotation = Quaternion.FromToRotation(elbow - shoulder, joint - shoulder) * upper.rotation;
            lower.rotation = Quaternion.FromToRotation(end.position - lower.position, shoulder + axis * d - lower.position) * lower.rotation;
            end.rotation = transform.rotation * wristLocal[i];
            MaximumFootError = Mathf.Max(MaximumFootError, Vector3.Distance(end.position, target));
        }

        float TravelLimit(float requested, out bool wall)
        {
            float limit = ObstacleDistance(origin, Mathf.Max(0, requested), out wall);
            // 몸의 중앙과 양옆 바닥을 확인하여 절벽·물가의 급경사로 돌진하지 않습니다.
            float lastY = origin.y - rootGroundOffset;
            for (float d = .75f; d <= limit + .74f; d += .75f)
            {
                float sample = Mathf.Min(d, limit);
                var p = origin + heading * sample;
                Vector3 ground;
                if (!InsideArena(p, 7) || !Ground(p, out ground) || Mathf.Abs(ground.y - lastY) > .6f)
                    return Mathf.Max(0, sample - .9f);
                lastY = ground.y;
                for (int side = -1; side <= 1; side += 2)
                {
                    Vector3 edge;
                    if (!Ground(p + transform.right * (laneWidth * .5f * side), out edge) || Mathf.Abs(edge.y - ground.y) > 1.1f)
                        return Mathf.Max(0, sample - .9f);
                }
            }
            return limit;
        }
        float ObstacleDistance(Vector3 p, float length, out bool blocked)
        {
            blocked = false; float distance = length;
            int count = Physics.BoxCastNonAlloc(p + heading * 1.4f + Vector3.up * 3.3f,
                new Vector3(laneWidth * .5f - .2f, 2.8f, 4.7f), heading, hits,
                Quaternion.LookRotation(heading), length + .15f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var hit = hits[i];
                if (hit.transform.IsChildOf(transform) || hit.transform.IsChildOf(player)
                    || hit.collider.GetComponentInParent<CombatHealth>() || hit.normal.y > .55f) continue;
                // 낮은 돌·비석 같은 장식은 거대한 보스의 벽 충돌로 취급하지 않습니다.
                if (hit.collider.bounds.max.y < p.y + 2.2f) continue;
                if (hit.distance - .15f < distance) { distance = Mathf.Max(0, hit.distance - .15f); blocked = true; }
            }
            return distance;
        }
        bool InsideArena(Vector3 p, float margin)
        {
            if (!arena) return true;
            var local = arena.transform.InverseTransformPoint(p) - arena.center;
            return Mathf.Abs(local.x) <= arena.size.x * .5f - margin
                && Mathf.Abs(local.z) <= arena.size.z * .5f - margin;
        }
        bool Ground(Vector3 p, out Vector3 result)
        {
            result = p; float nearest = float.PositiveInfinity;
            int count = Physics.RaycastNonAlloc(new Vector3(p.x, transform.position.y + 8, p.z), Vector3.down,
                hits, 20, groundMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var h = hits[i];
                if (h.transform.IsChildOf(transform) || h.transform.IsChildOf(player) || h.normal.y < .8f
                    || h.collider.GetComponentInParent<CombatHealth>() || h.distance >= nearest) continue;
                nearest = h.distance; result = h.point;
            }
            return nearest < float.PositiveInfinity;
        }
        void DrawWarning()
        {
            if (!warning) return;
            warning.enabled = State == Phase.Preparing;
            if (!warning.enabled) return;
            warning.widthMultiplier = laneWidth;
            warning.positionCount = 25;
            for (int i = 0; i < 25; i++)
            {
                var p = origin + heading * Mathf.Lerp(-3.3f, distance + 6.1f, i / 24f);
                Vector3 ground;
                if (Ground(p, out ground)) p.y = ground.y;
                warning.SetPosition(i, p + Vector3.up * .12f);
            }
            warningBlock.SetFloat("_Progress", Mathf.Clamp01(elapsed / preparationSeconds));
            warning.SetPropertyBlock(warningBlock);
        }
        void AddScrape(int index, Vector3 point)
        {
            var line = index == 0 ? leftScrape : rightScrape;
            int count = scrapeCounts[index];
            if (!line || count >= scrapePoints[index].Length) return;
            if (count > 0 && Vector3.Distance(scrapePoints[index][count - 1], point) < .015f) return;
            scrapePoints[index][count] = point; scrapeCounts[index] = ++count;
            line.positionCount = count;
            for (int i = 0; i < count; i++) line.SetPosition(i, scrapePoints[index][i]);
            line.enabled = count > 1;
        }
        void RestorePose()
        {
            if (poseBones == null) return;
            for (int i = 0; i < poseBones.Length; i++) if (poseBones[i])
            { poseBones[i].localPosition = positions[i]; poseBones[i].localRotation = rotations[i]; }
        }
        void Finish()
        {
            RestorePose(); State = Phase.Idle; elapsed = 0; pendingContact = -1;
            HideVisuals(); CompletedCharges++;
            if (animator) { animator.speed = animatorSpeed; if (encounter) encounter.ResumeLocomotion(); else animator.CrossFadeInFixedTime("Heavy Walk", .3f, 0, 0); }
            nextCharge = Time.time + cooldown;
            if (slam) slam.SuspendUntil(Time.time + .6f);
            if (coreLaser) coreLaser.SuspendUntil(Time.time + 1.2f);
            if (roar) roar.SuspendUntil(Time.time + 1.2f);
            poseBones = null;
        }
        void HideVisuals()
        { if (warning) warning.enabled = false; if (leftScrape) leftScrape.enabled = false; if (rightScrape) rightScrape.enabled = false; }
        static float Smooth(float t) { t = Mathf.Clamp01(t); return t * t * t * (t * (t * 6 - 15) + 10); }
        public void CancelAttack() { if (Active) Finish(); else HideVisuals(); }
        void OnDisable() { CancelAttack(); }
    }
}
