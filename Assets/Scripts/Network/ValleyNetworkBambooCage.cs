using Fusion;
using UnityEngine;

namespace DogLife
{
    // Hierarchy에서 만든 감옥 프리팹을 Fusion이 생성하고, 방장만 수명과 체력을 확정합니다.
    [DisallowMultipleComponent]
    public sealed class ValleyNetworkBambooCage : NetworkBehaviour
    {
        public ValleyBambooCage cage;
        [Networked] public Vector3 Point { get; set; }
        [Networked] public Quaternion Facing { get; set; }
        [Networked, Capacity(16)] public NetworkArray<float> Heights => default;
        [Networked] public int BornTick { get; set; }
        [Networked] public int BrokenTick { get; set; }
        [Networked] public float HitPoints { get; set; }
        [Networked] public PlayerRef Owner { get; set; }
        [Networked] int HitTick { get; set; }
        [Networked] Vector3 HitPoint { get; set; }
        [Networked] TickTimer Expires { get; set; }
        int shownHit;
        float Age(int tick) => Mathf.Max(0, (Runner.Tick.Raw - (tick - 1)) * Runner.DeltaTime);

        public void Configure(Vector3 point, Quaternion facing, float[] heights, PlayerRef owner)
        {
            Point = point; Facing = facing; Owner = owner;
            BornTick = Runner.Tick.Raw + 1; HitPoints = cage.health.maxHealth;
            for (int i = 0; i < Heights.Length; i++) Heights.Set(i, heights[i]);
            Expires = TickTimer.CreateFromSeconds(Runner, cage.lifetime);
        }
        public override void Spawned()
        {
            var heights = new float[Heights.Length];
            for (int i = 0; i < heights.Length; i++) heights[i] = Heights[i];
            cage.Place(Point, Facing, heights, Age(BornTick), true);
            cage.health.HitReceived += RecordHit;
            ApplyReplica();
        }
        void RecordHit(float damage, Vector3 point)
        {
            if (!Object || !Object.IsValid || !HasStateAuthority) return;
            HitPoint = point; HitTick = Runner.Tick.Raw + 1;
        }
        public override void FixedUpdateNetwork()
        {
            if (!HasStateAuthority) return;
            if (Expires.Expired(Runner) && !cage.IsBreaking) cage.Break();
            HitPoints = cage.IsBreaking ? 0 : cage.Health;
            if (cage.IsBreaking && BrokenTick == 0) BrokenTick = Runner.Tick.Raw + 1;
            if (BrokenTick != 0 && Age(BrokenTick) >= cage.breakSeconds) Runner.Despawn(Object);
        }
        public override void Render() { ApplyReplica(); }
        void ApplyReplica()
        {
            if (HasStateAuthority) return;
            if (HitTick != 0 && shownHit != HitTick)
            {
                shownHit = HitTick; cage.ApplyNetworkImpact(HitPoint, Age(HitTick));
            }
            // 체력 0 이벤트보다 종료 틱을 먼저 적용해 모든 관찰자가 같은 파괴 시점으로 복원합니다.
            if (BrokenTick != 0) cage.BreakAtAge(Age(BrokenTick));
            cage.health.ApplyNetworkHealth(HitPoints);
        }
        public override void Despawned(NetworkRunner runner, bool hasState)
        {
            if (cage && cage.health) cage.health.HitReceived -= RecordHit;
        }
    }
}
