using System.Collections.Generic;
using Fusion;
using UnityEngine;

namespace DogLife
{
    // SpringValley 전용 자기장입니다. 멀티에서는 방장 틱과 승인된 플레이어 위치만 사용합니다.
    [DisallowMultipleComponent]
    public sealed partial class ValleyStormZone : NetworkBehaviour
    {
        public static ValleyStormZone Instance { get; private set; }
        public Transform initialCenter;
        public CombatHealth soloPlayer;
        [Min(1)] public float initialRadius = 375;
        public Vector4 radiusFractions = new Vector4(.75f, .55f, .35f, .20f);
        public Vector4 damageFractions = new Vector4(.01f, .02f, .03f, .05f);
        [Min(0)] public float readyCountdown = 5, graceSeconds = 120;
        [Min(1)] public float waitSeconds = 60, shrinkSeconds = 60;
        [Networked] public int StartTick { get; set; }
        [Networked] public int PlannedPhases { get; set; }
        [Networked, Capacity(4)] public NetworkArray<Vector3> PhaseCenters => default;
        float soloStart = float.PositiveInfinity, soloNextDamage = float.PositiveInfinity;
        readonly Dictionary<int, float> nextDamage = new Dictionary<int, float>();
        bool NetworkSpawned => Object && Object.IsValid && Runner && Runner.IsRunning;
        public bool ClockReady => ValleyNetworkRules.Active ? NetworkSpawned && StartTick != 0 : !float.IsPositiveInfinity(soloStart);
        public float Elapsed => !ClockReady ? -readyCountdown : ValleyNetworkRules.Active
            ? (Runner.Tick.Raw - (StartTick - 1)) * Runner.DeltaTime : Time.unscaledTime - soloStart;
        public Snapshot Current => Evaluate(Elapsed);

        public struct Snapshot
        {
            public Vector3 center, nextCenter;
            public float radius, nextRadius, remaining, damageFraction;
            public int phase;
            public bool shrinking, final, grace;
            public bool Outside(Vector3 position) => new Vector2(position.x - center.x, position.z - center.z).sqrMagnitude > radius * radius;
            public float DistanceToSafety(Vector3 position) => Mathf.Max(0, new Vector2(position.x - center.x, position.z - center.z).magnitude - radius);
        }

        void Awake() { Instance = this; random = new System.Random(System.Guid.NewGuid().GetHashCode()); }
        void OnDestroy() { if (Instance == this) Instance = null; }
        public override void Spawned() { if (HasStateAuthority) { StartTick = 0; PlannedPhases = 0; } }

        // 모든 단계는 같은 시작 시각에서 계산하므로 프레임 누락이나 접속 시간에 따라 어긋나지 않습니다.
        public Snapshot Evaluate(float elapsed)
        {
            Vector3 center = initialCenter ? initialCenter.position : transform.position;
            float radius = initialRadius;
            var result = new Snapshot { center = center, radius = radius, grace = elapsed < graceSeconds };
            if (elapsed < 0) { result.remaining = -elapsed; return result; }
            if (elapsed < graceSeconds)
            {
                result.remaining = graceSeconds - elapsed;
                result.nextCenter = Center(0, center); result.nextRadius = PlannedCount > 0 ? Radius(0, radius) : 0;
                return result;
            }
            elapsed -= graceSeconds;
            for (int i = 0; i < 4; i++)
            {
                Vector3 target = Center(i, center);
                float targetRadius = Radius(i, radius);
                // Inspector 값을 바꾸더라도 다음 원 전체가 현재 원 안에 있도록 제한합니다.
                Vector3 delta = target - center; delta.y = 0;
                target = center + Vector3.ClampMagnitude(delta, Mathf.Max(0, radius - targetRadius));
                if (elapsed < waitSeconds + shrinkSeconds)
                {
                    bool shrinking = elapsed >= waitSeconds;
                    float t = shrinking ? Mathf.Clamp01((elapsed - waitSeconds) / shrinkSeconds) : 0;
                    return new Snapshot { center = Vector3.Lerp(center, target, t), radius = Mathf.Lerp(radius, targetRadius, t),
                        nextCenter = target, nextRadius = PlannedCount > i ? targetRadius : 0, phase = i + 1, shrinking = shrinking,
                        remaining = (shrinking ? waitSeconds + shrinkSeconds : waitSeconds) - elapsed,
                        damageFraction = Mathf.Max(0, damageFractions[i]) };
                }
                elapsed -= waitSeconds + shrinkSeconds; center = target; radius = targetRadius;
            }
            // 마지막 원을 유지합니다. 승리·탈출·자동 종료는 아직 연결하지 않습니다.
            return new Snapshot { center = center, radius = radius, phase = 4, final = true, damageFraction = Mathf.Max(0, damageFractions.w) };
        }
        float Radius(int phase, float previous) => Mathf.Clamp(initialRadius * radiusFractions[phase], .01f, previous);

        void Update()
        {
            if (ValleyNetworkRules.Active) return;
            if (!ClockReady && soloPlayer && soloPlayer.isActiveAndEnabled && !SeasonLoadingScreen.IsLoading)
                soloStart = Time.unscaledTime + readyCountdown;
            if (!ClockReady) return;
            PreparePhases(Elapsed);
            var state = Current;
            DamageOutside(soloPlayer, soloPlayer ? soloPlayer.transform.position : Vector3.zero, state, Elapsed, ref soloNextDamage);
        }
        public override void FixedUpdateNetwork()
        {
            if (!HasStateAuthority || !ValleyNetworkRules.Active) return;
            if (StartTick == 0)
            {
                bool any = false;
                foreach (var player in Runner.ActivePlayers)
                {
                    if (!Runner.TryGetPlayerObject(player, out var obj)) return;
                    var actor = obj.GetComponent<ValleyNetworkActor>();
                    if (!actor || !actor.Ready) return;
                    any = true;
                }
                if (any)
                {
                    PreparePhases(0);
                    StartTick = Runner.Tick.Raw + Mathf.CeilToInt(readyCountdown / Runner.DeltaTime) + 1;
                }
                return;
            }
            PreparePhases(Elapsed);
            var state = Current; float now = Elapsed;
            foreach (var actor in ValleyNetworkActor.Players)
            {
                if (!actor || !actor.Ready) continue;
                int id = actor.Object.InputAuthority.PlayerId;
                if (!nextDamage.TryGetValue(id, out float next)) next = float.PositiveInfinity;
                if (actor.ReturningToLobby) next = float.PositiveInfinity;
                else DamageOutside(actor.Health, actor.Position, state, now, ref next);
                nextDamage[id] = next;
            }
        }
        static void DamageOutside(CombatHealth health, Vector3 position, Snapshot state, float now, ref float next)
        {
            if (!health || !health.isActiveAndEnabled || health.Dead || state.grace || state.damageFraction <= 0 || !state.Outside(position))
            { next = float.PositiveInfinity; return; }
            // 바깥에 머문 1초마다 적용합니다. 안전지대 재진입 시 누적 대기시간을 초기화합니다.
            if (float.IsPositiveInfinity(next)) next = now + 1;
            if (now + .0001f < next) return;
            health.DamageValleyStorm(health.maxHealth * state.damageFraction);
            next = now + 1;
        }
#if UNITY_EDITOR
        [ContextMenu("테스트/다음 자기장 단계 (솔로 플레이 중)")]
        void PreviewNextPhase()
        {
            if (!Application.isPlaying || ValleyNetworkRules.Active) return;
            float elapsed = Mathf.Max(0, Elapsed);
            float next = elapsed < graceSeconds ? graceSeconds : graceSeconds + (Mathf.Floor((elapsed - graceSeconds) / (waitSeconds + shrinkSeconds)) + 1) * (waitSeconds + shrinkSeconds);
            soloStart = Time.unscaledTime - Mathf.Min(next, graceSeconds + 4 * (waitSeconds + shrinkSeconds));
            PreparePhases(Elapsed);
            soloNextDamage = float.PositiveInfinity;
        }
#endif
    }
}
