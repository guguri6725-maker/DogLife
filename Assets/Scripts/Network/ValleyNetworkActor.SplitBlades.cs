using Fusion;
using UnityEngine;

namespace DogLife
{
    public struct ValleySummonShot : INetworkStruct
    {
        public Vector3 Origin, Heading, EndPoint, Contact;
        public float EndAge;
        public NetworkBool Impact;
    }

    public sealed partial class ValleyNetworkActor
    {
        // 방장이 시작/충돌/쿨타임을 확정하고, 관찰자는 동일한 소환 동작을 재구성합니다.
        [Networked] int SplitStartTick { get; set; }
        [Networked] Vector3 SplitOrigin { get; set; }
        [Networked] Vector3 SplitHeading { get; set; }
        [Networked] float SplitReleaseAge { get; set; }
        [Networked] int SplitShotCount { get; set; }
        [Networked, Capacity(ValleySplitBlades.Capacity)] NetworkArray<ValleySummonShot> SplitShots => default;
        [Networked] TickTimer SplitCooldown { get; set; }
        int presentedSplitTick;
        ValleySplitBlades splitSkill;
        ValleySplitBlades SplitSkill => splitSkill ? splitSkill : splitSkill = motor.GetComponent<ValleySplitBlades>();
        float SplitElapsed => Mathf.Max(0, (Runner.Tick.Raw - (SplitStartTick - 1)) * Runner.DeltaTime);
        internal float SplitCooldownRemaining => SplitCooldown.RemainingTime(Runner) ?? 0;
        // 소환체가 멀리 달려가도 준비가 끝났으면 다른 스킬을 계속 사용할 수 있습니다.
        bool SplitBlocksAction => SplitStartTick != 0 && SplitReleaseAge < 0;
        internal void StartSplitBlades(int slot, Vector3 forward) => RPC_StartSplit(slot, forward);
        internal void FireSplitBlades(Ray ray, int count) => RPC_FireSplit(ray.origin, ray.direction, count);
        internal void CancelSplitBlades() => RPC_CancelSplit();

        [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
        void RPC_CancelSplit()
        {
            if (!Ready) return;
            // 이미 달려 나간 소환체는 유지하고, 발사 전 준비 상태만 방장에서 취소합니다.
            if (SplitStartTick != 0 && SplitReleaseAge >= 0)
            { RPC_CancelLocalSplit(); return; }
            SplitStartTick = 0; SplitReleaseAge = -1; SplitShotCount = 0;
            presentedSplitTick = 0;
            if (SplitSkill) SplitSkill.ClearCharge();
            RPC_CancelLocalSplit();
        }

        [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
        void RPC_StartSplit(int slot, Vector3 forward)
        {
            if (!Ready || ReturningToLobby || Health.Dead || SplitBlocksAction || BambooBlocksAction
                || BarkStartTick != 0 || WhirlwindStartTick != 0 || searchTarget
                || ActiveSkills.At(slot) != ValleyActiveSkill.SplitBlades || !SplitSkill || !SplitSkill.CanBegin()
                || !SplitCooldown.ExpiredOrNotRunning(Runner) || !Finite(forward)
                || forward.sqrMagnitude < .9f || forward.sqrMagnitude > 1.1f)
            { RPC_CancelLocalSplit(); return; }
            SplitHeading = Vector3.ProjectOnPlane(forward, Vector3.up).normalized;
            if (SplitHeading.sqrMagnitude < .5f) { RPC_CancelLocalSplit(); return; }
            SplitOrigin = SplitSkill.SpawnPoint(SplitHeading);
            SplitStartTick = Runner.Tick.Raw + 1; SplitReleaseAge = -1; SplitShotCount = 0;
            for (int i = 0; i < ValleySplitBlades.Capacity; i++) SplitShots.Set(i, new ValleySummonShot { EndAge = -1 });
            SplitSkill.Begin(0, SplitOrigin, SplitHeading, SplitSkill.SummonTint());
            presentedSplitTick = SplitStartTick;
        }
        [Rpc(RpcSources.StateAuthority, RpcTargets.InputAuthority)]
        void RPC_CancelLocalSplit() { if (SplitSkill) SplitSkill.RejectRequest(); }

        [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
        void RPC_FireSplit(Vector3 origin, Vector3 forward, int requestedCount)
        {
            if (!Ready || ReturningToLobby || Health.Dead || SplitStartTick == 0 || SplitReleaseAge >= 0
                || !SplitSkill || (potion && potion.IsHolding) || searchTarget
                || !Finite(origin) || !Finite(forward) || forward.sqrMagnitude < .9f || forward.sqrMagnitude > 1.1f
                || (origin - motor.transform.position).sqrMagnitude > 15 * 15)
            { RPC_CancelLocalSplit(); return; }
            // 대기 시간으로 모인 수는 방장 시계로 제한하고 발사 방향은 이 순간에 확정합니다.
            SplitReleaseAge = SplitElapsed;
            SplitShotCount = Mathf.Clamp(requestedCount, 1, SplitSkill.CountAt(SplitReleaseAge));
            SplitSkill.Release(SplitReleaseAge, SplitShotCount, forward, SplitSkill.ResolveAim(new Ray(origin, forward)));
            for (int i = 0; i < SplitShotCount; i++) SplitShots.Set(i, new ValleySummonShot {
                Origin = SplitSkill.OriginAt(i), Heading = SplitSkill.HeadingAt(i), EndAge = -1
            });
            SplitCooldown = TickTimer.CreateFromSeconds(Runner, SplitSkill.Cooldown);
        }

        internal void SyncSplitCharge(ValleySplitBlades skill)
        {
            if (Health.Dead || ReturningToLobby || (potion && potion.IsHolding))
            {
                if (HasStateAuthority) SplitStartTick = 0;
                skill.ClearCharge(); presentedSplitTick = 0; return;
            }
            if (SplitStartTick == 0)
            {
                if (presentedSplitTick != 0) skill.ClearCharge();
                presentedSplitTick = 0; return;
            }
            if (presentedSplitTick != SplitStartTick)
            {
                skill.Begin(SplitElapsed, SplitOrigin, SplitHeading, skill.SummonTint());
                presentedSplitTick = SplitStartTick;
            }
            if (!HasStateAuthority && SplitReleaseAge >= 0)
            {
                if (!skill.IsReleased)
                {
                    skill.Release(SplitReleaseAge, SplitShotCount, SplitHeading, SplitOrigin + SplitHeading * 100);
                }
                for (int i = 0; i < SplitShotCount; i++)
                {
                    // 각 발사 시점의 출발점과 높이를 그대로 받아 관찰자도 같은 공중 경로를 봅니다.
                    skill.SetLaunch(i, SplitShots[i].Origin, SplitShots[i].Heading);
                    skill.ApplyNetworkEnd(i, SplitShots[i].EndAge, SplitShots[i].EndPoint, SplitShots[i].Impact, SplitShots[i].Contact);
                }
            }
            skill.Advance(SplitElapsed, HasStateAuthority);
            if (HasStateAuthority)
            {
                for (int i = 0; i < SplitShotCount; i++)
                {
                    var shot = SplitShots[i];
                    shot.Origin = skill.OriginAt(i); shot.Heading = skill.HeadingAt(i);
                    shot.EndAge = skill.FinishAgeAt(i); shot.EndPoint = skill.PositionAt(i); shot.Impact = skill.ImpactAt(i);
                    shot.Contact = skill.ContactAt(i);
                    SplitShots.Set(i, shot);
                }
                if (!skill.IsActive) SplitStartTick = 0;
            }
        }
        internal void ReportSummonContact() => RPC_SummonContact();
        [Rpc(RpcSources.StateAuthority, RpcTargets.InputAuthority)]
        void RPC_SummonContact() { if (SplitSkill) SplitSkill.ContactFeedback(); }
    }
}
