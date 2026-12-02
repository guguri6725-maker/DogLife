using UnityEngine;

namespace DogLife
{
    // Hierarchy에 연결한 코어·갈비뼈·선 렌더러만 움직이며 새 오브젝트를 생성하지 않습니다.
    [DefaultExecutionOrder(400)]
    public sealed class ForestGuardianCoreLaser : MonoBehaviour
    {
        public enum Phase { Idle, Opening, Charging, Firing, Exposed, Closing }
        public Animator animator;
        public ForestGuardianTargetSlam slam;
        public ForestGuardianCharge charge;
        public ForestGuardianRoar roar;
        public ForestGuardianEncounter encounter;
        public Transform player, body, core;
        public Renderer coreRenderer;
        public Collider weakspot;
        public Transform[] limbBones = new Transform[12]; // 앞왼쪽·앞오른쪽·뒤왼쪽·뒤오른쪽: 위/아래/끝
        public SkinnedMeshRenderer[] ribs = new SkinnedMeshRenderer[12];
        public Collider[] ribColliders = new Collider[24];
        public LineRenderer beam, beamGlow, aimLine, impactRing;
        public float openingSeconds = .8f, chargeSeconds = 1f, firingSeconds = 4f;
        public float exposedSeconds = 3f, closingSeconds = .8f;
        public float trackingDegrees = 12f, maximumYaw = 65f, range = 36f;
        public float beamRadius = .28f, damageInterval = .8f, weakspotMultiplier = 1.5f;
        public float bodyLowering = 2.2f, coreLowering = 1.7f;
        public float bodyTurnDegrees = 10f, maximumBodyYaw = 40f;
        public float frontHandSpread = .9f;
        [Min(0), Tooltip("코어 앞을 비우도록 준비 동작에서 앞손을 뒤로 짚는 거리")]
        public float frontHandRetreat = 4.5f;
        public int slamsPerLaser = 2;
        public Phase State { get; private set; }
        public bool Active => State != Phase.Idle;
        public bool Vulnerable => State == Phase.Exposed;
        public Vector3 BeamEnd { get; private set; }
        public Vector3 BeamDirection => direction;
        public float PhaseTime => elapsed;
        public bool ReadyForOtherPattern => !Active && Time.time >= lastPatternEnd + 2 && Time.time >= suspendedUntil;
        float suspendedUntil;
        public void SuspendUntil(float until) { suspendedUntil = Mathf.Max(suspendedUntil, until); }
        float elapsed, nextDamage, lastPatternEnd, animatorSpeed;
        float bodyYaw;
        int completedAtLastLaser;
        Transform[] poseBones;
        Vector3[] positions;
        Quaternion[] rotations;
        Vector3[] planted = new Vector3[4];
        Quaternion[] wrists = new Quaternion[4];
        float[] upperLengths = new float[4], lowerLengths = new float[4];
        Vector3 direction, initialForward;
        readonly System.Collections.Generic.Dictionary<CombatHealth,float> networkLaserHits=new System.Collections.Generic.Dictionary<CombatHealth,float>();
        CombatHealth health, playerHealth;
        MaterialPropertyBlock coreBlock;
        Color baseTint;
        readonly RaycastHit[] hits = new RaycastHit[128];

        void Awake()
        {
            health = GetComponent<CombatHealth>();
            coreBlock = new MaterialPropertyBlock();
            if (coreRenderer) baseTint = coreRenderer.sharedMaterial.GetColor("_Tint");
            HideBeam();
            if (weakspot) weakspot.enabled = false;
        }
        void Start()
        {
            if (player) playerHealth = player.GetComponent<CombatHealth>();
            lastPatternEnd = Time.time;
        }
        public void SetNetworkTarget(Transform target)
        { player=target;playerHealth=target?target.GetComponent<CombatHealth>():null;}
        public bool TryBegin()
        {
            if (encounter && !encounter.CanAttack) return false;
            if (Active || !player || !core || !body || !animator || !slam || slam.IsAttacking
                || (charge && charge.Active) || (roar && roar.Active) || Time.time < suspendedUntil
                || (health && health.Dead) || (playerHealth && playerHealth.Dead)) return false;
            for (int i = 0; i < 12; i++) if (!limbBones[i]) return false;
            if (encounter) encounter.BeginAttack();
            poseBones = body.GetComponentsInChildren<Transform>();
            positions = new Vector3[poseBones.Length]; rotations = new Quaternion[poseBones.Length];
            for (int i = 0; i < poseBones.Length; i++)
            { positions[i] = poseBones[i].localPosition; rotations[i] = poseBones[i].localRotation; }
            for (int i = 0; i < 4; i++)
            {
                int k = i * 3;
                planted[i] = limbBones[k + 2].position; wrists[i] = limbBones[k + 2].rotation;
                upperLengths[i] = Vector3.Distance(limbBones[k].position, limbBones[k + 1].position);
                lowerLengths[i] = Vector3.Distance(limbBones[k + 1].position, planted[i]);
            }
            initialForward = transform.forward;
            bodyYaw = 0;
            direction = LimitedAim();
            animatorSpeed = animator.speed; animator.speed = 0;
            completedAtLastLaser = slam.CompletedAttacks;
            State = Phase.Opening; elapsed = 0; nextDamage = 0;
            return true;
        }
        void Update()
        {
            if ((health && health.Dead) || !player || (playerHealth && playerHealth.Dead && !ValleyNetworkRules.Active))
            { if (Active) Finish(); return; }
            if (!Active)
            {
                if ((charge && charge.Active) || (roar && roar.Active) || Time.time < suspendedUntil) return;
                // 근거리 내려찍기 두 번 후 연결하며, 멀리 머무는 플레이어에게도 주기적으로 사용합니다.
                if (slam && !slam.IsAttacking && Time.time - lastPatternEnd > 2
                    && Vector3.Distance(player.position, transform.position) < range
                    && (slam.CompletedAttacks - completedAtLastLaser >= slamsPerLaser || Time.time - lastPatternEnd >= 14))
                    TryBegin();
                return;
            }
            elapsed += Time.deltaTime;
            float duration = State == Phase.Opening ? openingSeconds : State == Phase.Charging ? chargeSeconds
                : State == Phase.Firing ? firingSeconds : State == Phase.Exposed ? exposedSeconds : closingSeconds;
            if (elapsed >= Mathf.Max(.05f, duration))
            {
                elapsed = 0;
                if (State == Phase.Closing) { Finish(); return; }
                State = (Phase)((int)State + 1);
                if (State == Phase.Exposed) HideBeam();
            }
        }
        void RestorePose()
        {
            if (poseBones == null) return;
            for (int i = 0; i < poseBones.Length; i++) if (poseBones[i])
            { poseBones[i].localPosition = positions[i]; poseBones[i].localRotation = rotations[i]; }
        }
        void LateUpdate()
        {
            if (!Active) return;
            RestorePose();
            float open = State == Phase.Opening ? Mathf.SmoothStep(0, 1, elapsed / openingSeconds)
                : State == Phase.Closing ? 1 - Mathf.SmoothStep(0, 1, elapsed / closingSeconds) : 1;
            // 손발을 늘리지 않고 몸통을 낮춘 뒤 2관절 IK로 원래 접지점을 유지합니다.
            body.position += Vector3.down * bodyLowering * open;
            body.rotation = Quaternion.AngleAxis(8 * open, transform.right) * body.rotation;
            float yaw = Vector3.SignedAngle(initialForward, Vector3.ProjectOnPlane(direction, Vector3.up), Vector3.up);
            // 가슴·고개·코어가 조준을 함께 따라가되, 접지한 팔다리가 과하게 비틀리지 않게 제한합니다.
            if (State == Phase.Opening || State == Phase.Charging || State == Phase.Firing)
                bodyYaw = Mathf.MoveTowardsAngle(bodyYaw, Mathf.Clamp(yaw, -maximumBodyYaw, maximumBodyYaw),
                    bodyTurnDegrees * Time.deltaTime);
            Quaternion torsoTurn = Quaternion.AngleAxis(bodyYaw * open, Vector3.up);
            body.rotation = torsoTurn * body.rotation;
            // 노출 중에는 마지막 방향을 유지하고, 닫힐 때 천천히 원래 자세로 돌아옵니다.
            core.position += (Vector3.down * coreLowering + torsoTurn * transform.forward * .65f) * open;
            for (int i = 0; i < 4; i++) SolveLimb(i, open);
            for (int i = 0; i < ribs.Length; i++)
                if (ribs[i] && ribs[i].sharedMesh.blendShapeCount > 0) ribs[i].SetBlendShapeWeight(0, open * 100);
            foreach (var c in ribColliders) if (c) c.enabled = open < .1f;
            if (weakspot) weakspot.enabled = Vulnerable;
            float glow = State == Phase.Charging ? Mathf.Lerp(1, 2.8f, elapsed / chargeSeconds)
                : State == Phase.Firing ? 2.7f : Vulnerable ? 1.35f : 1;
            if (coreRenderer)
            {
                coreBlock.SetColor("_Tint", baseTint * glow);
                coreRenderer.SetPropertyBlock(coreBlock);
            }
            if (State != Phase.Charging && State != Phase.Firing) { HideBeam(); return; }
            Vector3 desired = LimitedAim();
            direction = Vector3.RotateTowards(direction, desired, trackingDegrees * Mathf.Deg2Rad * Time.deltaTime, 0).normalized;
            // LateUpdate에서 옮긴 손·팔 콜라이더를 같은 프레임의 광선 검사에 반영합니다.
            Physics.SyncTransforms();
            DrawAndDamageBeam();
        }
        Vector3 LimitedAim()
        {
            // 시작 조준에도 동일한 제한을 적용해 등 뒤로 갑자기 발사하지 않습니다.
            Vector3 wanted = player.position + Vector3.up * .65f - core.position;
            float yaw = Mathf.Clamp(Vector3.SignedAngle(initialForward, Vector3.ProjectOnPlane(wanted, Vector3.up), Vector3.up), -maximumYaw, maximumYaw);
            Vector3 horizontal = Quaternion.AngleAxis(yaw, Vector3.up) * initialForward;
            float pitch = Mathf.Clamp(Mathf.Atan2(wanted.y, new Vector2(wanted.x, wanted.z).magnitude), -.7f, .35f);
            return horizontal * Mathf.Cos(pitch) + Vector3.up * Mathf.Sin(pitch);
        }
        void DrawAndDamageBeam()
        {
            Vector3 origin = core.position;
            float distance = range; Vector3 normal = -direction;
            // 지형과 벽을 먼저 검사해 레이저와 피해가 장애물을 통과하지 않게 합니다.
            int count = Physics.SphereCastNonAlloc(origin, beamRadius, direction, hits, range,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var h = hits[i];
                if (h.transform.IsChildOf(player) || (ValleyNetworkRules.Active && h.collider.GetComponentInParent<PlayerMotor>())) continue;
                // 코어 내부의 몸통만 제외합니다. 앞팔과 손은 광선과 피해를 실제로 가립니다.
                if (h.transform.IsChildOf(transform) && !IsFrontArm(h.transform)) continue;
                if (h.distance < distance) { distance = h.distance; normal = h.normal; }
            }
            BeamEnd = origin + direction * distance;
            bool fire = State == Phase.Firing;
            SetLine(aimLine, !fire, origin, BeamEnd, .045f, new Color(.4f, .9f, 1, .55f));
            float pulse = 1 + .06f * Mathf.Sin(Time.time * 37);
            SetLine(beam, fire, origin, BeamEnd, beamRadius * 2 * pulse, new Color(.76f, 1, 1, 1));
            SetLine(beamGlow, fire, origin, BeamEnd, beamRadius * 4.5f * pulse, new Color(.12f, .72f, .9f, .45f));
            if (impactRing)
            {
                impactRing.enabled = true;
                Vector3 right = Vector3.Cross(normal, Vector3.up).normalized;
                if (right.sqrMagnitude < .01f) right = Vector3.right;
                Vector3 up = Vector3.Cross(normal, right).normalized;
                float radius = fire ? .65f * pulse : .32f;
                impactRing.positionCount = 49;
                impactRing.widthMultiplier = fire ? .10f : .035f;
                impactRing.startColor = impactRing.endColor = fire ? new Color(.6f, 1, 1, 1) : new Color(.4f, .9f, 1, .6f);
                for (int i = 0; i < 49; i++)
                {
                    float a = i * Mathf.PI * 2 / 48;
                    impactRing.SetPosition(i, BeamEnd + normal * .04f + (right * Mathf.Cos(a) + up * Mathf.Sin(a)) * radius);
                }
            }
            if(ValleyNetworkRules.Server)
            {
                if(!fire)return;
                for(int i=0;i<count;i++)
                {
                    var hp=hits[i].collider.GetComponentInParent<CombatHealth>();
                    if(!hp||!hp.player||hits[i].distance>distance||hp.Dead)continue;
                    if(networkLaserHits.TryGetValue(hp,out var until)&&Time.time<until)continue;
                    hp.Damage(1);networkLaserHits[hp]=Time.time+damageInterval;
                }
                return;
            }
            if (!fire || Time.time < nextDamage || !playerHealth) return;
            // 매 프레임 피해를 주지 않고, 실제 광선에 닿았을 때만 기존 대시 무적을 거쳐 처리합니다.
            for (int i = 0; i < count; i++)
                if (hits[i].transform.IsChildOf(player) && hits[i].distance <= distance)
                { playerHealth.Damage(1); nextDamage = Time.time + damageInterval; break; }
        }
        bool IsFrontArm(Transform part)
        {
            return (limbBones[0] && part.IsChildOf(limbBones[0]))
                || (limbBones[3] && part.IsChildOf(limbBones[3]));
        }
        static void SetLine(LineRenderer line, bool visible, Vector3 from, Vector3 to, float width, Color color)
        {
            if (!line) return;
            line.enabled = visible; if (!visible) return;
            line.positionCount = 2; line.widthMultiplier = width;
            line.startColor = line.endColor = color;
            line.SetPosition(0, from); line.SetPosition(1, to);
        }
        void SolveLimb(int index, float open)
        {
            int k = index * 3; var upper = limbBones[k]; var lower = limbBones[k + 1]; var end = limbBones[k + 2];
            // 양손을 바깥·뒤쪽으로 짚어 회전하는 코어 앞에 발사 공간을 확보합니다.
            Vector3 target = planted[index];
            if (index < 2) target += transform.right * (index == 0 ? 1 : -1) * frontHandSpread * open
                - initialForward * frontHandRetreat * open
                + Vector3.up * (.65f * Mathf.Sin(Mathf.PI * open));
            Vector3 origin = upper.position, elbow = lower.position, toward = target - origin;
            float a = upperLengths[index], b = lowerLengths[index];
            float d = Mathf.Clamp(toward.magnitude, Mathf.Abs(a - b) + .01f, a + b - .01f);
            Vector3 axis = toward.normalized;
            Vector3 bend = Vector3.ProjectOnPlane(elbow - origin, axis).normalized;
            if (bend.sqrMagnitude < .01f) bend = transform.right;
            float along = (a * a - b * b + d * d) / (2 * d);
            Vector3 goal = origin + axis * d;
            Vector3 joint = origin + axis * along + bend * Mathf.Sqrt(Mathf.Max(0, a * a - along * along));
            upper.rotation = Quaternion.FromToRotation(elbow - origin, joint - origin) * upper.rotation;
            lower.rotation = Quaternion.FromToRotation(end.position - lower.position, goal - lower.position) * lower.rotation;
            end.rotation = wrists[index];
        }
        public bool IsWeakspot(Vector3 point)
        { return Vulnerable && weakspot && weakspot.enabled && (weakspot.ClosestPoint(point) - point).sqrMagnitude < .04f; }
        void HideBeam()
        { if (beam) beam.enabled = false; if (beamGlow) beamGlow.enabled = false; if (aimLine) aimLine.enabled = false; if (impactRing) impactRing.enabled = false; }
        void Finish()
        {
            RestorePose(); State = Phase.Idle; elapsed = 0; HideBeam();
            if (weakspot) weakspot.enabled = false;
            foreach (var r in ribs) if (r && r.sharedMesh.blendShapeCount > 0) r.SetBlendShapeWeight(0, 0);
            foreach (var c in ribColliders) if (c) c.enabled = true;
            if (coreRenderer) coreRenderer.SetPropertyBlock(null);
            if (animator) { animator.speed = animatorSpeed; if (encounter) encounter.ResumeLocomotion(); else animator.CrossFadeInFixedTime("Heavy Walk", .25f, 0, 0); }
            lastPatternEnd = Time.time;
            if (slam) slam.SuspendUntil(Time.time + 1);
            poseBones = null;
        }
        public void CancelAttack() { if (Active) Finish(); else HideBeam(); }
        void OnDisable() { CancelAttack(); }
    }
}
