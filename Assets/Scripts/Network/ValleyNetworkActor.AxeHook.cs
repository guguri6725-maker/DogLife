using Fusion;
using UnityEngine;

namespace DogLife
{
    public sealed partial class ValleyNetworkActor
    {
        [Networked] int AxeHookStartTick { get; set; }
        [Networked] TickTimer AxeHookCooldown { get; set; }
        [Networked] ValleyAxeHookState AxeHookState { get; set; }
        ValleyAxeHook axeHook;
        int presentedAxeHookTick;
        ValleyAxeHook HookSkill => axeHook ? axeHook : axeHook = motor.GetComponent<ValleyAxeHook>();
        internal bool AxeHookBlocksAction => AxeHookStartTick != 0;
        internal float AxeHookCooldownRemaining => AxeHookCooldown.RemainingTime(Runner) ?? 0;
        float AxeHookElapsed => Mathf.Max(0, (Runner.Tick.Raw - (AxeHookStartTick - 1)) * Runner.DeltaTime);
        internal void StartAxeHook(int slot, Vector3 direction, Vector3 aim) => RPC_StartAxeHook(slot, direction, aim);
        internal void CancelAxeHook() => RPC_CancelAxeHook();

        [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
        void RPC_StartAxeHook(int slot, Vector3 direction, Vector3 aim)
        {
            // 장착·무기·생존·쿨타임과 입력값을 방장이 검사한 뒤에만 시전을 확정합니다.
            if (!Ready || ReturningToLobby || Health.Dead || AxeHookBlocksAction || BambooBlocksAction
                || searchTarget || BarkStartTick != 0 || WhirlwindStartTick != 0 || SplitBlocksAction
                || ActiveSkills.At(slot) != ValleyActiveSkill.AxeHook || !HookSkill || !HookSkill.CanBegin
                || !AxeHookCooldown.ExpiredOrNotRunning(Runner) || !Finite(direction) || !Finite(aim)
                || direction.sqrMagnitude < .01f)
            { RPC_RejectAxeHook(); return; }
            direction.Normalize();
            // 클라이언트는 조준 방향만 제안합니다. 출발점·최대 사거리·충돌체는 서버의 값을 씁니다.
            var offset = aim - motor.transform.position;
            aim = motor.transform.position + Vector3.ClampMagnitude(offset, Mathf.Max(100, HookSkill.range * 2));
            if (!HookSkill.BeginCast(0, direction, aim)) { RPC_RejectAxeHook(); return; }
            AxeHookStartTick = Runner.Tick.Raw + 1;
            presentedAxeHookTick = AxeHookStartTick;
            AxeHookCooldown = TickTimer.CreateFromSeconds(Runner, HookSkill.cooldown);
            AxeHookState = HookSkill.CaptureNetworkState();
        }
        [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
        void RPC_CancelAxeHook()
        {
            // 우클릭 취소는 발사 전 예고 동작에서만 받으며 사용한 쿨타임은 유지합니다.
            if (AxeHookStartTick == 0 || !HookSkill || HookSkill.Released) return;
            HookSkill.Cancel(); AxeHookStartTick = 0; AxeHookState = default;
        }
        [Rpc(RpcSources.StateAuthority, RpcTargets.InputAuthority)]
        void RPC_RejectAxeHook() { if (AxeHookStartTick == 0 && HookSkill) HookSkill.Cancel(); }

        internal void SyncAxeHook(ValleyAxeHook skill)
        {
            if (HasStateAuthority && AxeHookStartTick != 0)
            {
                if (ReturningToLobby || Health.Dead || BambooPushed || !skill.CanContinueState) skill.Cancel();
                else skill.AdvanceCast(AxeHookElapsed);
                AxeHookState = skill.CaptureNetworkState();
                if (!skill.IsCasting) AxeHookStartTick = 0;
            }
            if (AxeHookStartTick == 0 || Health.Dead || ReturningToLobby)
            {
                if (presentedAxeHookTick != 0) skill.Cancel();
                presentedAxeHookTick = 0; return;
            }
            if (HasStateAuthority) return;
            var snapshot = AxeHookState;
            if (snapshot.Phase == 0) return;
            if (presentedAxeHookTick != AxeHookStartTick)
            {
                if (!skill.BeginCast(AxeHookElapsed, snapshot.Heading, snapshot.Release + snapshot.Heading * skill.range)) return;
                presentedAxeHookTick = AxeHookStartTick;
            }
            skill.ApplyNetworkState(snapshot, AxeHookElapsed);
        }

        void CleanupAxeHook() { if (HookSkill) HookSkill.Cancel(); }
    }
}
