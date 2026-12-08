using Fusion;
using UnityEngine;

namespace DogLife
{
    public struct ValleyBonePose : INetworkStruct { public Vector3 Position, Scale; public Quaternion Rotation; }
    public struct ValleyLineStyle : INetworkStruct { public int Count; public float Width; public Color Start, End; public NetworkBool Enabled; }

    // 보스 판단은 방장만 실행합니다. 클라이언트는 같은 뼈·경고선·코어 상태를 표시합니다.
    [DefaultExecutionOrder(10000)]
    public sealed class ValleyNetworkBoss : NetworkBehaviour
    {
        public ForestGuardianEncounter encounter;
        [Networked] public Vector3 Position { get; set; }
        [Networked] public Quaternion Rotation { get; set; }
        [Networked] public float Health { get; set; }
        [Networked] public Color CoreColor { get; set; }
        [Networked] public int Target { get; set; }
        [Networked] float SlowRemaining { get; set; }
        [Networked] float SlowMultiplier { get; set; }
        [Networked] int SlowSampleTick { get; set; }
        ValleyBarkSlow barkSlow;
        [Networked, Capacity(128)] public NetworkArray<ValleyBonePose> Poses => default;
        [Networked, Capacity(64)] public NetworkArray<NetworkBool> Visible => default;
        [Networked, Capacity(128)] public NetworkArray<NetworkBool> Solid => default;
        [Networked, Capacity(12)] public NetworkArray<ValleyLineStyle> Lines => default;
        [Networked, Capacity(1536)] public NetworkArray<Vector3> Points => default;
        Transform[] parts;
        Renderer[] renderers;
        Collider[] colliders;
        LineRenderer[] lines;
        ParticleSystem[] particles;
        CombatHealth health;
        MaterialPropertyBlock block;
        public void ReportImpact(Vector3 point,Vector3 direction,float power,Color tint,int attacker, float damage, bool emphasized, int group, bool cameraFeedback,bool contactVfx=true,bool enhancedSword=false,bool axeImpact=false)
        { if(Object&&Object.IsValid&&HasStateAuthority)RPC_Impact(point,direction,power,tint,attacker,damage,emphasized,group,cameraFeedback,contactVfx,enhancedSword,axeImpact); }
        [Rpc(RpcSources.StateAuthority,RpcTargets.All)]
        void RPC_Impact(Vector3 point,Vector3 direction,float power,Color tint,int attacker, float damage, bool emphasized, int group, bool cameraFeedback,bool contactVfx,bool enhancedSword,bool axeImpact)
        { ValleyNetworkImpact.Replay(point,direction,power,tint,attacker,health,damage,emphasized,group,cameraFeedback,contactVfx,enhancedSword,axeImpact); }
        public override void Spawned()
        {
            parts = GetComponentsInChildren<Transform>(true); renderers = GetComponentsInChildren<Renderer>(true);
            lines = GetComponentsInChildren<LineRenderer>(true); particles = GetComponentsInChildren<ParticleSystem>(true);
            colliders=GetComponentsInChildren<Collider>(true);
            health = GetComponent<CombatHealth>(); block = new MaterialPropertyBlock();
            barkSlow = GetComponent<ValleyBarkSlow>();
            if (parts.Length > 128 || lines.Length > 12 || renderers.Length > 64 || colliders.Length > 128) { Debug.LogError("Guardian network pose capacity exceeded"); return; }
            if (!HasStateAuthority)
            {
                // 사망 자세와 IK까지 수신하므로 로컬 Animator가 다시 덮어쓰지 않습니다.
                foreach (var behaviour in GetComponents<MonoBehaviour>())
                    if (behaviour.GetType().Name.StartsWith("ForestGuardian") || behaviour is CombatFeedback) behaviour.enabled = false;
                encounter.agent.enabled = false; encounter.animator.enabled = false;
            }
            else Capture();
        }
        void LateUpdate()
        {
            if (!Object || !Object.IsValid || parts == null) return;
            if (HasStateAuthority) { Capture(); return; }
            transform.SetPositionAndRotation(Position, Rotation); health.ApplyNetworkHealth(Health);
            // 보스 이동은 방장이 처리하고 클라이언트는 같은 감속 연기만 표시합니다.
            if (barkSlow) barkSlow.ApplyNetwork(SlowMultiplier,
                SlowRemaining - Mathf.Max(0, (Runner.Tick.Raw - SlowSampleTick) * Runner.DeltaTime));
            for (int i = 1; i < parts.Length; i++) { var p = Poses[i]; parts[i].localPosition = p.Position; parts[i].localRotation = p.Rotation; parts[i].localScale = p.Scale; }
            for (int i = 0; i < renderers.Length; i++) renderers[i].enabled = Visible[i];
            for(int i=0;i<colliders.Length;i++)colliders[i].enabled=Solid[i];
            for (int i = 0; i < lines.Length; i++)
            {
                var style = Lines[i]; var line = lines[i]; line.enabled = style.Enabled; line.positionCount = style.Count;
                line.widthMultiplier = style.Width; line.startColor = style.Start; line.endColor = style.End;
                for (int j = 0; j < style.Count; j++) line.SetPosition(j, Points[i * 128 + j]);
            }
            var core = encounter.laser.coreRenderer;
            if (core) { core.GetPropertyBlock(block); block.SetColor("_Tint", CoreColor); core.SetPropertyBlock(block); }
        }
        void Capture()
        {
            Position = transform.position; Rotation = transform.rotation; Health = health.Current;
            SlowRemaining = barkSlow ? barkSlow.Remaining : 0;
            SlowMultiplier = barkSlow ? barkSlow.Multiplier : 1; SlowSampleTick = Runner.Tick.Raw;
            var actor = ValleyNetworkRules.Actor(encounter.player); Target = actor && actor.Ready ? actor.Object.InputAuthority.PlayerId : 0;
            for (int i = 1; i < parts.Length; i++) Poses.Set(i, new ValleyBonePose { Position = parts[i].localPosition, Rotation = parts[i].localRotation, Scale = parts[i].localScale });
            for(int i=0;i<colliders.Length;i++)Solid.Set(i,colliders[i].enabled);
            for (int i = 0; i < renderers.Length; i++) Visible.Set(i, renderers[i].enabled && renderers[i].gameObject.activeInHierarchy);
            for (int i = 0; i < lines.Length; i++)
            {
                var line = lines[i]; int count = Mathf.Min(128, line.positionCount);
                Lines.Set(i, new ValleyLineStyle { Count = count, Width = line.widthMultiplier, Start = line.startColor, End = line.endColor, Enabled = line.enabled });
                for (int j = 0; j < count; j++) Points.Set(i * 128 + j, line.GetPosition(j));
            }
            var core = encounter.laser.coreRenderer;
            if (core) { core.GetPropertyBlock(block); CoreColor = block.HasColor("_Tint")?block.GetColor("_Tint"):core.sharedMaterial.GetColor("_Tint"); }
        }
        public void FootContact(int index, bool audio)
        { if (Object && Object.IsValid && HasStateAuthority) RPC_Foot(index, audio); }
        [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
        void RPC_Foot(int index, bool audio)
        { if (!HasStateAuthority) GetComponent<ForestGuardianFootfall>().Land(index, audio); }
        public void RoarParticle(ParticleSystem system, Vector3 point, Vector3 velocity, float size, float lifetime, Color color)
        {
            if (Object && Object.IsValid && HasStateAuthority) RPC_Particle(System.Array.IndexOf(particles, system), point, velocity, size, lifetime, color);
        }
        [Rpc(RpcSources.StateAuthority, RpcTargets.All, Channel = RpcChannel.Unreliable)]
        void RPC_Particle(int index, Vector3 point, Vector3 velocity, float size, float lifetime, Color color)
        {
            if (HasStateAuthority || index < 0 || index >= particles.Length) return;
            var system = particles[index]; if (!system.isPlaying) system.Play();
            system.Emit(new ParticleSystem.EmitParams { position = point, velocity = velocity, startSize = size, startLifetime = lifetime, startColor = color }, 1);
        }
    }
}
