using UnityEngine;

namespace DogLife
{
    // 접지한 네 다리는 길이를 유지하고, 포효로 발생한 고리의 가장자리만 한 번 피해를 줍니다.
    [DefaultExecutionOrder(140)]
    public sealed class ForestGuardianRoar : MonoBehaviour
    {
        public enum Phase { Idle, Preparing, Wave, Recovering }
        public Animator animator;
        public ForestGuardianEncounter encounter;
        public Transform player, body, neck, head;
        public Transform[] limbBones = new Transform[12];
        public ForestGuardianTargetSlam slam;
        public ForestGuardianCoreLaser coreLaser;
        public ForestGuardianCharge charge;
        public Renderer coreRenderer;
        public BoxCollider arena;
        public LineRenderer wave, halo;
        public ParticleSystem dust, petals;
        public LayerMask groundMask = 1 << 8;
        [Header("포효 준비 · 충격파 · 빈틈")]
        [Min(.6f)] public float preparationSeconds = 2.1f;
        [Min(.5f)] public float recoverySeconds = 1.5f;
        public float firstDelay = 12f, cooldown = 18f;
        public float startRadius = 2f, maximumRadius = 26f, waveSpeed = 12f;
        public float waveWidth = .8f, waveHeight = 1.1f, damage = 1f;
        public float handSpread = .75f, frontPivotHeight = 1.45f, hindPivotHeight = .95f;
        [Header("예고 자세와 발성 시점")]
        public float crouchDepth = 2.4f, chestRise = 1.3f, headLift = 30f;
        public float handLift = .9f, handAdvance = .45f;
        [Min(.05f)] public float releaseDelay = .16f;
        public Phase State { get; private set; }
        public bool Active => State != Phase.Idle;
        public bool ReadyForOrbitResponse => isActiveAndEnabled && !Active && Time.time >= nextRoar && Time.time >= suspendedUntil;
        public float PhaseTime => elapsed;
        public float WaveRadius { get; private set; }
        public int CompletedRoars { get; private set; }
        public int DamageContacts { get; private set; }
        public float MaximumFootError { get; private set; }

        const int Segments = 96;
        readonly Vector3[] circle = new Vector3[Segments + 1];
        readonly Vector3[] planted = new Vector3[4], settled = new Vector3[4];
        readonly Quaternion[] wrists = new Quaternion[4];
        readonly float[] upperLengths = new float[4], lowerLengths = new float[4];
        readonly RaycastHit[] hits = new RaycastHit[128];
        Transform[] poseBones;
        Vector3[] posePositions;
        Quaternion[] poseRotations;
        readonly System.Collections.Generic.HashSet<CombatHealth> networkContacts=new System.Collections.Generic.HashSet<CombatHealth>();
        readonly System.Collections.Generic.Dictionary<CombatHealth,Vector3> networkPrevious=new System.Collections.Generic.Dictionary<CombatHealth,Vector3>();
        CombatHealth health, playerHealth;
        PlayerMotor playerMotor;
        CapsuleCollider playerCapsule;
        ForestGuardianHitResponse hitResponse;
        MaterialPropertyBlock coreBlock;
        Color coreTint;
        Vector3 center, previousPlayer;
        float elapsed, nextRoar, suspendedUntil, animatorSpeed, nextParticles;
        bool contacted;
        readonly bool[] handPlanted = new bool[2];

        void Awake()
        {
            health = GetComponent<CombatHealth>();
            hitResponse = GetComponent<ForestGuardianHitResponse>();
            coreBlock = new MaterialPropertyBlock();
            if (coreRenderer) coreTint = coreRenderer.sharedMaterial.GetColor("_Tint");
            HideVisuals();
        }
        void Start()
        {
            if (player)
            {
                playerHealth = player.GetComponent<CombatHealth>();
                playerMotor = player.GetComponent<PlayerMotor>();
                playerCapsule = player.GetComponent<CapsuleCollider>();
            }
            nextRoar = Time.time + firstDelay;
        }
        public void SuspendUntil(float until) { suspendedUntil = Mathf.Max(suspendedUntil, until); }

        public void SetNetworkTarget(Transform target)
        { player=target;playerHealth=target?target.GetComponent<CombatHealth>():null;playerMotor=target?target.GetComponent<PlayerMotor>():null;playerCapsule=target?target.GetComponent<CapsuleCollider>():null;}
        public bool TryBegin()
        {
            networkContacts.Clear();networkPrevious.Clear();
            if (encounter && !encounter.CanAttack) return false;
            if (!isActiveAndEnabled || Active || !player || !body || !neck || !head || !animator
                || Time.time < nextRoar || Time.time < suspendedUntil || (slam && slam.IsAttacking) || (charge && charge.Active)
                || (coreLaser && !coreLaser.ReadyForOtherPattern) || (hitResponse && hitResponse.Staggered)
                || (health && health.Dead) || (playerHealth && playerHealth.Dead)
                || !InsideArena(player.position) || Horizontal(player.position - transform.position) > maximumRadius) return false;
            if (limbBones == null || limbBones.Length != 12) return false;
            foreach (var b in limbBones) if (!b) return false;
            if (!Ground(transform.position, out center)) return false;

            // 걷는 도중에도 현재 자세에서 보간하며 뼈의 크기는 변경하지 않습니다.
            if (encounter) encounter.BeginAttack();
            poseBones = body.GetComponentsInChildren<Transform>();
            posePositions = new Vector3[poseBones.Length]; poseRotations = new Quaternion[poseBones.Length];
            for (int i = 0; i < poseBones.Length; i++)
            { posePositions[i] = poseBones[i].localPosition; poseRotations[i] = poseBones[i].localRotation; }
            for (int i = 0; i < 4; i++)
            {
                int k = i * 3;
                planted[i] = limbBones[k + 2].position; wrists[i] = limbBones[k + 2].rotation;
                upperLengths[i] = Vector3.Distance(limbBones[k].position, limbBones[k + 1].position);
                lowerLengths[i] = Vector3.Distance(limbBones[k + 1].position, planted[i]);
                var p = planted[i];
                if (i < 2) p += transform.right * (i == 0 ? 1 : -1) * handSpread + transform.forward * handAdvance;
                Vector3 ground;
                if (Ground(p, out ground)) p.y = ground.y + (i < 2 ? frontPivotHeight : hindPivotHeight);
                settled[i] = p;
            }
            animatorSpeed = animator.speed; animator.speed = 0;
            State = Phase.Preparing; elapsed = 0; nextParticles = 0;
            WaveRadius = startRadius; previousPlayer = player.position;
            contacted = false; DamageContacts = 0; MaximumFootError = 0;
            handPlanted[0] = handPlanted[1] = false;
            return true;
        }

        void Update()
        {
            if (!player || (health && health.Dead) || (playerHealth && playerHealth.Dead && !ValleyNetworkRules.Active))
            { if (Active) Finish(false); return; }
            if (!Active)
            { if (Time.time >= nextRoar) TryBegin(); return; }
            elapsed += Time.deltaTime;
            if (State == Phase.Preparing && elapsed >= preparationSeconds)
            { State = Phase.Wave; elapsed = 0; WaveRadius = startRadius; nextParticles = 0; }
            if (State == Phase.Wave && elapsed >= releaseDelay)
            {
                float previousRadius = WaveRadius;
                // 몸이 앞으로 실리는 발성 순간에 맞춰 충격파와 피해를 함께 시작합니다.
                WaveRadius = Mathf.Min(maximumRadius, startRadius + (elapsed - releaseDelay) * waveSpeed);
                DamageRing(previousRadius, WaveRadius);
                if (WaveRadius >= maximumRadius)
                { State = Phase.Recovering; elapsed = 0; }
            }
            else if (State == Phase.Recovering && elapsed >= recoverySeconds) Finish(true);
            previousPlayer = player.position;
        }

        void LateUpdate()
        {
            if (!Active) return;
            RestorePose();
            float t = Mathf.Clamp01(elapsed / preparationSeconds);
            RoarPose pose;
            var crouched = new RoarPose(crouchDepth, -.35f, 10, 10, 8);
            var braced = new RoarPose(crouchDepth - .3f, -.65f, 6, 4, 3);
            var ready = new RoarPose(crouchDepth - chestRise, -.6f, -7, -headLift * .47f, -headLift * .53f);
            var release = new RoarPose(crouchDepth - .75f, .6f, 7, -5, -9);
            var held = new RoarPose(crouchDepth - .9f, .2f, 2, -7, -10);
            var exhausted = new RoarPose(crouchDepth - .6f, .2f, 9, 10, 10);
            if (State == Phase.Preparing)
            {
                // 낮게 모으기 → 양손 다시 짚기 → 크게 들이마시기 → 마지막 0.34초 버티기.
                pose = t < .28f ? Blend(default, crouched, t / .28f)
                    : t < .45f ? Blend(crouched, braced, (t - .28f) / .17f)
                    : t < .84f ? Blend(braced, ready, (t - .45f) / .39f) : ready;
            }
            else if (State == Phase.Wave)
            {
                float finish = releaseDelay + (maximumRadius - startRadius) / waveSpeed;
                pose = elapsed < releaseDelay ? Blend(ready, release, elapsed / releaseDelay)
                    : elapsed < releaseDelay + .3f ? Blend(release, held, (elapsed - releaseDelay) / .3f)
                    : elapsed < 1 ? held : Blend(held, exhausted, (elapsed - 1) / Mathf.Max(.2f, finish - 1));
                // 짧은 어깨 떨림은 발성 직후에만 감쇠합니다.
                if (elapsed >= releaseDelay) pose.pitch += 1.8f * Mathf.Sin((elapsed - releaseDelay) * 29) * Mathf.Exp(-(elapsed - releaseDelay) * 6);
            }
            else pose = Blend(exhausted, default, (elapsed - .35f) / Mathf.Max(.1f, recoverySeconds - .35f));
            body.position += Vector3.down * pose.lower + transform.forward * pose.forward;
            body.rotation = Quaternion.AngleAxis(pose.pitch, transform.right) * body.rotation;
            neck.rotation = Quaternion.AngleAxis(pose.neck, transform.right) * neck.rotation;
            head.rotation = Quaternion.AngleAxis(pose.head, transform.right) * head.rotation;
            for (int i = 0; i < 4; i++)
            {
                float step = State == Phase.Preparing ? Smooth((t - (i == 0 ? .06f : i == 1 ? .24f : 0)) / (i < 2 ? .22f : .28f)) : 1;
                float stepBack = State == Phase.Recovering
                    ? Smooth((elapsed - (i == 0 ? .35f : i == 1 ? .55f : .75f)) / (recoverySeconds - (i == 0 ? .35f : i == 1 ? .55f : .75f))) : 0;
                var goal = Vector3.Lerp(planted[i], settled[i], step * (1 - stepBack));
                float lift = State == Phase.Preparing && i < 2 ? handLift * Mathf.Sin(Mathf.PI * step)
                    : State == Phase.Recovering ? .3f * Mathf.Sin(Mathf.PI * stepBack) : 0;
                goal += Vector3.up * lift;
                SolveLimb(i, goal);
                if (i < 2 && State == Phase.Preparing)
                {
                    limbBones[i * 3 + 2].rotation = Quaternion.AngleAxis(-10 * Mathf.Sin(Mathf.PI * step), transform.right) * wrists[i];
                    if (!handPlanted[i] && step >= .999f) { handPlanted[i] = true; EmitHandPlant(i); }
                }
            }
            if (coreRenderer)
            {
                float glow = State == Phase.Preparing ? 1 + 1.1f * Smooth((t - .4f) / .44f)
                    : State == Phase.Wave ? 1 + 1.1f * Mathf.Exp(-Mathf.Max(0, elapsed - releaseDelay) * 2) : 1;
                coreRenderer.GetPropertyBlock(coreBlock); coreBlock.SetColor("_Tint", coreTint * glow);
                coreRenderer.SetPropertyBlock(coreBlock);
            }
            DrawVisuals();
        }

        // 큰 준비 자세들을 부드럽게 연결하고 손발은 시차를 두어 움직입니다.
        struct RoarPose
        {
            public float lower, forward, pitch, neck, head;
            public RoarPose(float y, float z, float p, float n, float h)
            { lower = y; forward = z; pitch = p; neck = n; head = h; }
        }
        static RoarPose Blend(RoarPose a, RoarPose b, float t)
        {
            t = Smooth(t);
            return new RoarPose(Mathf.Lerp(a.lower, b.lower, t), Mathf.Lerp(a.forward, b.forward, t),
                Mathf.Lerp(a.pitch, b.pitch, t), Mathf.Lerp(a.neck, b.neck, t), Mathf.Lerp(a.head, b.head, t));
        }
        void EmitHandPlant(int index)
        {
            Vector3 ground;
            if (!Ground(settled[index], out ground)) return;
            for (int i = 0; i < 14; i++)
            {
                float a = i * Mathf.PI * 2 / 14;
                Vector3 radial = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                Emit(dust, ground + radial * .5f, radial * 1.3f + Vector3.up * .3f, 1.1f, .75f, new Color(.87f, .82f, .66f, .6f));
            }
        }

        void SolveLimb(int index, Vector3 target)
        {
            int k = index * 3; var upper = limbBones[k]; var lower = limbBones[k + 1]; var end = limbBones[k + 2];
            Vector3 origin = upper.position, elbow = lower.position, toward = target - origin;
            float a = upperLengths[index], b = lowerLengths[index];
            float d = Mathf.Clamp(toward.magnitude, Mathf.Abs(a - b) + .001f, a + b - .001f);
            Vector3 axis = toward.sqrMagnitude > .00001f ? toward.normalized : Vector3.down;
            Vector3 bend = Vector3.ProjectOnPlane(elbow - origin, axis).normalized;
            if (bend.sqrMagnitude < .01f) bend = transform.right * (index % 2 == 0 ? 1 : -1);
            float along = (a * a - b * b + d * d) / (2 * d);
            Vector3 joint = origin + axis * along + bend * Mathf.Sqrt(Mathf.Max(0, a * a - along * along));
            upper.rotation = Quaternion.FromToRotation(elbow - origin, joint - origin) * upper.rotation;
            lower.rotation = Quaternion.FromToRotation(end.position - lower.position, origin + axis * d - lower.position) * lower.rotation;
            end.rotation = wrists[index];
            MaximumFootError = Mathf.Max(MaximumFootError, Vector3.Distance(end.position, target));
        }

        void DamageRing(float previousRadius, float radius)
        {
            if(ValleyNetworkRules.Server)
            {
                foreach(var actor in ValleyNetworkActor.Players)
                {
                    if(!actor||actor.Health.Dead||networkContacts.Contains(actor.Health))continue;
                    var p=actor.motor.transform.position;
                    float beforeRadius=networkPrevious.TryGetValue(actor.Health,out var previous)?Horizontal(previous-center)-previousRadius:Horizontal(p-center)-previousRadius;
                    networkPrevious[actor.Health]=p;
                    float afterRadius=Horizontal(p-center)-radius;
                    float tolerance=waveWidth*.5f+actor.motor.GetComponent<CapsuleCollider>().radius;
                    if(!InsideArena(p)||Mathf.Min(beforeRadius,afterRadius)>tolerance||Mathf.Max(beforeRadius,afterRadius)<-tolerance)continue;
                    if(!Ground(p,out var floor)||actor.motor.GetComponent<CapsuleCollider>().bounds.min.y>floor.y+waveHeight||Occluded(p))continue;
                    networkContacts.Add(actor.Health);actor.Health.Damage(damage);DamageContacts++;
                }
                return;
            }
            if (contacted || !playerHealth || !InsideArena(player.position)) return;
            float capsuleRadius = playerCapsule ? playerCapsule.radius * Mathf.Max(player.lossyScale.x, player.lossyScale.z) : .35f;
            float width = waveWidth * .5f + capsuleRadius;
            // 플레이어와 고리의 프레임 간 상대 이동을 검사해 빠른 대시도 놓치지 않습니다.
            float before = Horizontal(previousPlayer - center) - previousRadius;
            float after = Horizontal(player.position - center) - radius;
            if (Mathf.Min(before, after) > width || Mathf.Max(before, after) < -width) return;
            Vector3 ground;
            if (!Ground(player.position, out ground)) return;
            float feet = playerCapsule ? playerCapsule.bounds.min.y : player.position.y;
            if (feet > ground.y + waveHeight || feet < ground.y - .8f || Occluded(player.position)) return;
            contacted = true; DamageContacts++;
            float hp = playerHealth.Current;
            playerHealth.Damage(damage);
            // 무적으로 피한 접촉은 소비하며, 무적이 끝난 뒤 같은 고리에 다시 맞지 않습니다.
            if (playerHealth.Current < hp && playerMotor)
                playerMotor.ApplyKnockback(Vector3.ProjectOnPlane(player.position - center, Vector3.up).normalized, 4, .3f, .18f);
        }
        bool Occluded(Vector3 target)
        {
            var origin = center + Vector3.up * .7f;
            var offset = target + Vector3.up * .7f - origin;
            int n = Physics.RaycastNonAlloc(origin, offset.normalized, hits, offset.magnitude,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var h = hits[i];
                if (h.transform.IsChildOf(transform) || h.transform.IsChildOf(player)
                    || h.collider.GetComponentInParent<CombatHealth>() || h.normal.y > .6f) continue;
                if (h.collider.bounds.max.y > center.y + 1.3f) return true;
            }
            return false;
        }

        void DrawVisuals()
        {
            bool preparing = State == Phase.Preparing || (State == Phase.Wave && elapsed < releaseDelay);
            bool expanding = State == Phase.Wave && elapsed >= releaseDelay;
            if (wave) wave.enabled = expanding;
            if (halo) halo.enabled = expanding;
            // 준비는 몸동작과 입자로 알리고 바닥 고리는 실제 발사 순간부터 표시합니다.
            if (expanding)
            {
                BuildCircle(WaveRadius);
                // 마지막 0.2m에서만 사라져, 눈에 보이는 고리와 실제 범위가 일치합니다.
                float fade = Mathf.Clamp01((maximumRadius - WaveRadius) / .2f);
                SetRing(wave, waveWidth, new Color(.72f, 1, .79f, fade));
                SetRing(halo, waveWidth * 2.5f, new Color(.24f, .8f, .44f, .22f * fade));
            }
            if ((preparing || expanding) && Time.time >= nextParticles)
            {
                nextParticles = Time.time + .085f;
                EmitPetals(preparing);
            }
        }
        void BuildCircle(float radius)
        {
            for (int i = 0; i < Segments; i++)
            {
                float angle = i * Mathf.PI * 2 / Segments;
                Vector3 p = center + new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * radius, ground;
                if (Ground(p, out ground)) p.y = ground.y;
                circle[i] = p + Vector3.up * .14f;
            }
            circle[Segments] = circle[0];
        }
        void SetRing(LineRenderer line, float width, Color color)
        {
            if (!line) return;
            line.widthMultiplier = width; line.startColor = line.endColor = color;
            line.positionCount = circle.Length; line.SetPositions(circle);
        }
        void EmitPetals(bool inward)
        {
            // Hierarchy의 입자 시스템을 재사용하므로 패턴 반복으로 오브젝트가 누적되지 않습니다.
            for (int i = 0; i < (inward ? 8 : 24); i++)
            {
                float a = Random.value * Mathf.PI * 2;
                Vector3 radial = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                Vector3 p = center + radial * (inward ? Random.Range(5, 8) : WaveRadius), ground;
                if (!InsideArena(p) || !Ground(p, out ground)) continue;
                Emit(petals, ground, radial * (inward ? -1.8f : 3) + Vector3.up * (inward ? .65f : 1.25f),
                    Random.Range(.16f, .24f), inward ? .8f : 1.1f, new Color(1, .65f, .78f, 1));
                if (i % 3 == 0) Emit(dust, ground, radial * (inward ? -.7f : 2) + Vector3.up * .25f,
                    inward ? .65f : 1.15f, .7f, new Color(.87f, .82f, .66f, .5f));
            }
        }
        static void Emit(ParticleSystem system, Vector3 point, Vector3 velocity, float size, float lifetime, Color color)
        {
            if (!system) return;
            if (!system.isPlaying) system.Play(false);
            var p = new ParticleSystem.EmitParams
            {
                position = point + Vector3.up * .18f, velocity = velocity, startSize = size,
                startLifetime = lifetime, startColor = color, rotation = Random.value * 360,
                angularVelocity = Random.Range(-100f, 100f)
            };
            system.Emit(p, 1);
            var net=system.GetComponentInParent<ValleyNetworkBoss>();if(net)net.RoarParticle(system,point,velocity,size,lifetime,color);
        }
        bool Ground(Vector3 p, out Vector3 result)
        {
            result = p; float nearest = float.PositiveInfinity;
            int count = Physics.RaycastNonAlloc(new Vector3(p.x, transform.position.y + 8, p.z), Vector3.down,
                hits, 20, groundMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var h = hits[i];
                if (h.transform.IsChildOf(transform) || h.transform.IsChildOf(player) || h.normal.y < .65f
                    || h.collider.GetComponentInParent<CombatHealth>() || h.distance >= nearest) continue;
                nearest = h.distance; result = h.point;
            }
            return nearest < float.PositiveInfinity;
        }
        bool InsideArena(Vector3 p)
        {
            if (!arena) return true;
            Vector3 local = arena.transform.InverseTransformPoint(p) - arena.center;
            return Mathf.Abs(local.x) <= arena.size.x * .5f && Mathf.Abs(local.z) <= arena.size.z * .5f;
        }
        void RestorePose()
        {
            if (poseBones == null) return;
            for (int i = 0; i < poseBones.Length; i++) if (poseBones[i])
            { poseBones[i].localPosition = posePositions[i]; poseBones[i].localRotation = poseRotations[i]; }
        }
        void Finish(bool completed)
        {
            RestorePose(); State = Phase.Idle; elapsed = 0; HideVisuals();
            if (coreRenderer)
            { coreRenderer.GetPropertyBlock(coreBlock); coreBlock.SetColor("_Tint", coreTint); coreRenderer.SetPropertyBlock(coreBlock); }
            if (animator) { animator.speed = animatorSpeed; if (encounter) encounter.ResumeLocomotion(); else animator.CrossFadeInFixedTime("Heavy Walk", .3f, 0, 0); }
            if (completed) CompletedRoars++;
            nextRoar = Time.time + cooldown;
            if (slam) slam.SuspendUntil(Time.time + .6f);
            if (charge) charge.SuspendUntil(Time.time + 1);
            if (coreLaser) coreLaser.SuspendUntil(Time.time + 1);
            poseBones = null; posePositions = null; poseRotations = null;
        }
        void HideVisuals()
        {
            if (wave) wave.enabled = false; if (halo) halo.enabled = false;
            if (dust) dust.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            if (petals) petals.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
        }
        static float Horizontal(Vector3 v) { return new Vector2(v.x, v.z).magnitude; }
        static float Smooth(float t) { t = Mathf.Clamp01(t); return t * t * t * (t * (t * 6 - 15) + 10); }
        public void CancelAttack() { if (Active) Finish(false); else HideVisuals(); }
        void OnDisable() { CancelAttack(); }
    }
}
