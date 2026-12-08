using Fusion;
using UnityEngine;

namespace DogLife
{
    public sealed partial class ValleyNetworkActor
    {
        [Networked] NetworkBool BambooAiming { get; set; }
        [Networked] TickTimer BambooCageCooldown { get; set; }
        [Networked] int BambooShoveStartTick { get; set; }
        [Networked] int BambooShoveReleaseTick { get; set; }
        [Networked] Vector3 BambooHeading { get; set; }
        [Networked] Vector3 BambooReleaseOrigin { get; set; }
        [Networked] float BambooTravel { get; set; }
        [Networked] NetworkBool BambooShoveCancelled { get; set; }
        [Networked] TickTimer BambooShoveCooldown { get; set; }
        [Networked] TickTimer BambooPushEnds { get; set; }
        ValleyBambooCageSkill bambooCage;
        ValleyBambooShove bambooShove;
        ValleyNetworkBambooCage ownedBamboo;
        int presentedBambooTick;
        float nextCageRequest;
        ValleyBambooCageSkill CageSkill => bambooCage ? bambooCage : bambooCage = motor.GetComponent<ValleyBambooCageSkill>();
        ValleyBambooShove ShoveSkill => bambooShove ? bambooShove : bambooShove = motor.GetComponent<ValleyBambooShove>();
        internal float BambooShoveCooldownRemaining => BambooShoveCooldown.RemainingTime(Runner) ?? 0;
        internal float BambooCageCooldownRemaining => BambooCageCooldown.RemainingTime(Runner) ?? 0;
        bool BambooPushed => !BambooPushEnds.ExpiredOrNotRunning(Runner);
        bool BambooBlocksAction => BambooAiming || BambooShoveStartTick != 0 || BambooPushed || AxeHookBlocksAction;
        float BambooShoveElapsed => Mathf.Max(0, (Runner.Tick.Raw - (BambooShoveStartTick - 1)) * Runner.DeltaTime);
        internal void SetBambooAiming(bool aiming, int slot) => RPC_BambooAim(aiming, slot);
        internal void PlaceBamboo(int slot, Vector3 point, float yaw) => RPC_PlaceBamboo(slot, point, yaw);
        internal void StartBambooShove(int slot) => RPC_StartBambooShove(slot);
        internal void CancelBambooShove() => RPC_CancelBambooShove();

        [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
        void RPC_BambooAim(NetworkBool aiming, int slot)
        {
            if (!aiming) { BambooAiming = false; return; }
            BambooAiming = Ready && !ReturningToLobby && !Health.Dead && !BambooPushed && !AxeHookBlocksAction
                && ActiveSkills.At(slot) == ValleyActiveSkill.BambooCage && BambooShoveStartTick == 0
                && BarkStartTick == 0 && WhirlwindStartTick == 0 && !SplitBlocksAction && !searchTarget
                && CageSkill && CageSkill.CanBeginState;
            if (!BambooAiming) RPC_ResolveBambooPlacement();
        }
        [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
        void RPC_PlaceBamboo(int slot, Vector3 point, float yaw)
        {
            bool allowed = Ready && !ReturningToLobby && !Health.Dead && BambooAiming && !BambooPushed && !AxeHookBlocksAction
                && ActiveSkills.At(slot) == ValleyActiveSkill.BambooCage && BambooShoveStartTick == 0
                && BarkStartTick == 0 && WhirlwindStartTick == 0 && !SplitBlocksAction && !searchTarget;
            BambooAiming = false;
            try
            {
                if (!allowed || !BambooCageCooldown.ExpiredOrNotRunning(Runner) || Time.unscaledTime < nextCageRequest || !CageSkill
                    || !CageSkill.ValidateNetworkPlacement(point, yaw, out var snapped, out var facing, out var floors)) return;
                var prefab = CageSkill.networkCagePrefab;
                if (!prefab) return;
                // 피해·체력·수명·지형별 높이는 클라이언트 입력으로 받지 않습니다.
                var instance = Runner.Spawn(prefab, snapped, facing, Object.InputAuthority,
                    (runner, obj) => obj.GetComponent<ValleyNetworkBambooCage>().Configure(snapped, facing, floors, Object.InputAuthority));
                if (!instance) return;
                if (ownedBamboo && ownedBamboo.cage) ownedBamboo.cage.Break();
                ownedBamboo = instance.GetComponent<ValleyNetworkBambooCage>();
                // 클라이언트 HUD와 설치 제한이 같은 서버 타이머를 사용합니다.
                BambooCageCooldown = TickTimer.CreateFromSeconds(Runner, CageSkill.cooldown);
                nextCageRequest = Time.unscaledTime + .15f;
            }
            finally { RPC_ResolveBambooPlacement(); }
        }
        [Rpc(RpcSources.StateAuthority, RpcTargets.InputAuthority)]
        void RPC_ResolveBambooPlacement() { if (CageSkill) CageSkill.ResolveNetworkPlacement(); }

        [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
        void RPC_StartBambooShove(int slot)
        {
            if (!Ready || ReturningToLobby || Health.Dead || BambooBlocksAction || searchTarget
                || ActiveSkills.At(slot) != ValleyActiveSkill.BambooShove || BarkStartTick != 0
                || WhirlwindStartTick != 0 || SplitBlocksAction || !ShoveSkill || !ShoveSkill.CanBeginState
                || !BambooShoveCooldown.ExpiredOrNotRunning(Runner))
            { RPC_RejectBambooShove(); return; }
            BambooHeading = Vector3.ProjectOnPlane(bag.weapons.AimDirection, Vector3.up).normalized;
            if (BambooHeading.sqrMagnitude < .01f) BambooHeading = motor.Facing;
            if (!ShoveSkill.BeginCast(0, BambooHeading)) { RPC_RejectBambooShove(); return; }
            BambooShoveStartTick = Runner.Tick.Raw + 1; BambooShoveReleaseTick = 0;
            BambooShoveCancelled = false; presentedBambooTick = BambooShoveStartTick;
            BambooShoveCooldown = TickTimer.CreateFromSeconds(Runner, ShoveSkill.cooldown);
        }
        [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
        void RPC_CancelBambooShove()
        {
            BambooShoveCancelled = true; BambooShoveStartTick = 0;
            if (ShoveSkill) ShoveSkill.Cancel();
        }
        [Rpc(RpcSources.StateAuthority, RpcTargets.InputAuthority)]
        void RPC_RejectBambooShove() { if (ShoveSkill && BambooShoveStartTick == 0) ShoveSkill.RejectNetworkCast(); }

        internal void SyncBambooShove(ValleyBambooShove skill)
        {
            if (HasStateAuthority && BambooShoveStartTick != 0)
            {
                if (ReturningToLobby || BambooPushed || !skill.CanContinueState)
                { BambooShoveCancelled = true; BambooShoveStartTick = 0; }
                else
                {
                    skill.AdvanceCast(BambooShoveElapsed, true);
                    BambooHeading = skill.CastDirection;
                    if (skill.Released && BambooShoveReleaseTick == 0)
                    {
                        BambooShoveReleaseTick = BambooShoveStartTick;
                        BambooReleaseOrigin = skill.ReleaseOrigin; BambooTravel = skill.MaximumTravel;
                    }
                    if (BambooShoveElapsed >= skill.Duration) BambooShoveStartTick = 0;
                }
            }
            if (BambooShoveStartTick == 0 || ReturningToLobby || Health.Dead)
            {
                if (presentedBambooTick != 0)
                { if (BambooShoveCancelled || Health.Dead || ReturningToLobby) skill.Cancel(); else skill.Finish(); }
                presentedBambooTick = 0; return;
            }
            if (HasStateAuthority || skill.NetworkCancelPending) return;
            if (presentedBambooTick != BambooShoveStartTick)
            {
                if (!skill.BeginCast(BambooShoveElapsed, BambooHeading)) return;
                presentedBambooTick = BambooShoveStartTick;
            }
            skill.SetNetworkHeading(BambooHeading);
            if (BambooShoveReleaseTick == BambooShoveStartTick)
                skill.ApplyRelease(BambooReleaseOrigin, BambooHeading, BambooTravel);
            skill.AdvanceCast(BambooShoveElapsed, false);
        }

        // 이 프로젝트의 이동 물리는 입력 소유자가 처리하므로, 방장이 승인한 넉백만 소유자에게 전달합니다.
        public void ApplyBambooPush(Vector3 direction, float distance, float seconds)
        {
            if (!Ready || !HasStateAuthority || ReturningToLobby || Health.Dead) return;
            BambooPushEnds = TickTimer.CreateFromSeconds(Runner, seconds + .15f);
            RPC_ReceiveBambooPush(direction, 2 * distance / seconds, seconds);
        }
        [Rpc(RpcSources.StateAuthority, RpcTargets.InputAuthority)]
        void RPC_ReceiveBambooPush(Vector3 direction, float speed, float seconds)
        {
            if (!IsLocal || Health.Dead || ReturningToLobby) return;
            combat.Cancel(); if (CageSkill) CageSkill.CancelPreview();
            if (ShoveSkill) ShoveSkill.Cancel();
            if (HookSkill) HookSkill.Cancel();
            motor.ApplyKnockback(direction, speed, 0, seconds);
        }
        internal void ReportBambooShoveHit(Vector3 point) => RPC_BambooShoveHit(point);
        [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
        void RPC_BambooShoveHit(Vector3 point)
        { if (!HasStateAuthority && ShoveSkill) ShoveSkill.ReplayNetworkImpact(point); }

        void CleanupBamboo()
        {
            if (CageSkill) CageSkill.ResolveNetworkPlacement();
            if (ShoveSkill) ShoveSkill.Cancel();
            if (ownedBamboo && ownedBamboo.Object && ownedBamboo.Object.IsValid && ownedBamboo.HasStateAuthority)
                ownedBamboo.cage.Break();
        }
    }
}
