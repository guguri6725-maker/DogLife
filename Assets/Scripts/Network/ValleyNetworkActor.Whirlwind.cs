using Fusion;
using UnityEngine;

namespace DogLife
{
    public sealed partial class ValleyNetworkActor
    {
        // 단발 RPC만으로 재생하지 않아 늦게 관찰한 플레이어도 현재 회전 위치를 복원합니다.
        [Networked] int WhirlwindStartTick { get; set; }
        [Networked] TickTimer WhirlwindCooldown { get; set; }
        [Networked] Vector3 WhirlwindHeading { get; set; }
        int presentedWhirlwindTick;
        ValleyWhirlwindPreview whirlwindSkill;
        ValleyWhirlwindPreview WhirlwindSkill => whirlwindSkill ? whirlwindSkill
            : whirlwindSkill = motor.GetComponent<ValleyWhirlwindPreview>();
        internal float WhirlwindElapsed => Mathf.Max(0, (Runner.Tick.Raw - (WhirlwindStartTick - 1)) * Runner.DeltaTime);
        internal float WhirlwindCooldownRemaining => WhirlwindCooldown.RemainingTime(Runner) ?? 0;

        internal void StartWhirlwind(int slot) => RPC_StartWhirlwind(slot);

        internal void ReportWhirlwindHit(Vector3 point) => RPC_WhirlwindHitSound(point);

        // 피해·섬광·카메라는 기존 명중 동기화를 쓰고, 타격음만 관찰 화면에 추가합니다.
        [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
        void RPC_WhirlwindHitSound(Vector3 point)
        {
            if (!HasStateAuthority && WhirlwindSkill) WhirlwindSkill.ReplayHitSound(point);
        }

        [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
        void RPC_StartWhirlwind(int slot)
        {
            if (WhirlwindStartTick != 0) return;
            if (!Ready || ReturningToLobby || Health.Dead || ActiveSkills.At(slot) != ValleyActiveSkill.Whirlwind
                || !WhirlwindCooldown.ExpiredOrNotRunning(Runner)
                || BambooBlocksAction || SplitBlocksAction || BarkStartTick != 0 || !WhirlwindSkill || !WhirlwindSkill.CanBegin())
            {
                RPC_RejectWhirlwind();
                return;
            }
            // 방향과 장비·피해 값은 방장 상태에서 취하고 클라이언트가 전송한 피해 값은 받지 않습니다.
            WhirlwindHeading = WhirlwindSkill.spirit.RestingSwordFacing;
            if (!WhirlwindSkill.Begin(0, WhirlwindHeading)) { RPC_RejectWhirlwind(); return; }
            WhirlwindStartTick = Runner.Tick.Raw + 1;
            // 실제 시전이 시작된 경우에만 서버의 12초 쿨타임을 확정합니다.
            WhirlwindCooldown = TickTimer.CreateFromSeconds(Runner, WhirlwindSkill.cooldown);
            presentedWhirlwindTick = WhirlwindStartTick;
        }

        [Rpc(RpcSources.StateAuthority, RpcTargets.InputAuthority)]
        void RPC_RejectWhirlwind() { if (WhirlwindSkill) WhirlwindSkill.Stop(); }

        internal void SyncWhirlwind(ValleyWhirlwindPreview skill)
        {
            if (HasStateAuthority && WhirlwindStartTick != 0
                && (!skill.CanContinue || ReturningToLobby || WhirlwindElapsed >= skill.Duration))
                WhirlwindStartTick = 0;
            if (WhirlwindStartTick == 0 || Health.Dead || ReturningToLobby)
            {
                if (presentedWhirlwindTick != 0) skill.Stop();
                presentedWhirlwindTick = 0;
                return;
            }
            if (presentedWhirlwindTick == WhirlwindStartTick) return;
            if (skill.Begin(WhirlwindElapsed, WhirlwindHeading)) presentedWhirlwindTick = WhirlwindStartTick;
        }
    }
}
