using Fusion;
using UnityEngine;

namespace DogLife
{
    public sealed partial class ValleyNetworkActor
    {
        // Store the start tick so a newly observing peer can reconstruct the current formation.
        [Networked] int SplitStartTick { get; set; }
        int presentedSplitTick, releasedSplitTick;
        ValleySplitBlades splitSkill;
        ValleySplitBlades SplitSkill => splitSkill ? splitSkill : splitSkill = motor.GetComponent<ValleySplitBlades>();
        float SplitElapsed => Mathf.Max(0, (Runner.Tick.Raw - (SplitStartTick - 1)) * Runner.DeltaTime);

        internal void StartSplitBlades(int slot) => RPC_StartSplit(slot);
        internal void FireSplitBlades(Ray ray, int count) => RPC_FireSplit(ray.origin, ray.direction, count);

        [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
        void RPC_StartSplit(int slot)
        {
            if (SplitStartTick != 0) return;
            if (!Ready || ReturningToLobby || BarkStartTick != 0 || ActiveSkills.At(slot) != ValleyActiveSkill.SplitBlades || !SplitSkill || !SplitSkill.CanBegin())
            {
                RPC_CancelLocalSplit();
                return;
            }
            SplitStartTick = Runner.Tick.Raw + 1;
            SplitSkill.Begin(0);
        }

        [Rpc(RpcSources.StateAuthority, RpcTargets.InputAuthority)]
        void RPC_CancelLocalSplit() { if (SplitSkill) SplitSkill.ClearCharge(); }

        internal void SyncSplitCharge(ValleySplitBlades skill)
        {
            if (Health.Dead || ReturningToLobby || (potion && potion.IsHolding))
            {
                if (HasStateAuthority) SplitStartTick = 0;
                if (skill.OwnsSwordVisual) skill.ClearCharge();
                presentedSplitTick = 0;
                return;
            }
            if (SplitStartTick == 0)
            {
                if (presentedSplitTick != 0 && !IsLocal) skill.ClearCharge();
                presentedSplitTick = 0;
                return;
            }
            if (SplitStartTick == presentedSplitTick || SplitStartTick == releasedSplitTick) return;
            presentedSplitTick = SplitStartTick;
            skill.Begin(SplitElapsed);
        }

        [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
        void RPC_FireSplit(Vector3 origin, Vector3 forward, int requestedCount)
        {
            if (!Ready || ReturningToLobby || Health.Dead || SplitStartTick == 0 || (potion && potion.IsHolding)
                || !Finite(origin) || !Finite(forward) || forward.sqrMagnitude < .9f || forward.sqrMagnitude > 1.1f
                || (origin - motor.transform.position).sqrMagnitude > 15 * 15)
            {
                SplitStartTick = 0;
                if (SplitSkill) SplitSkill.ClearCharge();
                RPC_CancelLocalSplit();
                return;
            }
            // Only the server selects a hurtbox and caps the count against its own clock.
            int count = Mathf.Clamp(requestedCount, 1, SplitSkill.CountAt(SplitElapsed + Runner.DeltaTime));
            SplitSkill.ResolveAim(new Ray(origin, forward), out var point, out var target);
            var targetObject = target ? target.GetComponentInParent<NetworkObject>() : null;
            var offset = target ? target.transform.InverseTransformPoint(point) : Vector3.zero;
            int tick = SplitStartTick;
            SplitStartTick = 0;
            SplitSkill.Launch(count, point, forward, target, offset, tick);
            RPC_ShowSplitVolley(tick, count, point, forward, targetObject ? targetObject.Id : default, offset);
        }

        [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
        void RPC_ShowSplitVolley(int tick, int count, Vector3 point, Vector3 forward, NetworkId targetId, Vector3 offset)
        {
            releasedSplitTick = tick;
            if (HasStateAuthority || !SplitSkill || ReturningToLobby || Health.Dead) return;
            CombatHealth target = null;
            if (targetId.IsValid && Runner.TryFindObject(targetId, out var obj))
            {
                var player = obj.GetComponent<ValleyNetworkActor>();
                target = player ? player.Health : obj.GetComponent<CombatHealth>();
            }
            SplitSkill.Launch(count, point, forward, target, offset, tick);
        }

        internal void ReportSplitHit(int volley, int blade, Vector3 point, Vector3 normal) =>
            RPC_SplitHit(volley, blade, point, normal);

        [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
        void RPC_SplitHit(int volley, int blade, Vector3 point, Vector3 normal)
        {
            if (!HasStateAuthority && SplitSkill) SplitSkill.ReceiveHit(volley, blade, point, normal);
        }
    }
}
