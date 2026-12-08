using UnityEngine;

namespace DogLife
{
    // 솔로 Inspector 미리보기입니다. 무기, 피해 판정, 자원 소모는 실행하지 않습니다.
    [DisallowMultipleComponent]
    public sealed class ValleyCastAnimationPreview : MonoBehaviour
    {
        public ShibaParticleAnimation bodyAnimation;
        public PlayerMotor motor;
        public CombatHealth health;
        public BasicWeaponCombat combat;
        public ValleyPotionUse potionUse;
        [Tooltip("솔로 플레이 중 체크하면 강아지의 시전 예고 동작만 한 번 미리 봅니다.")]
        public bool playOnce;

        void Update()
        {
            if (!playOnce) return;
            playOnce = false;
            TryPreview();
        }

        public bool CanStartSkill(bool allowAirborne = false)
        {
            // 스킬 사용 조건과 제자리 예고 자세 조건을 분리해 이동·대시 중 입력도 받습니다.
            if (!CanStartState(allowAirborne) || !motor.readInput || !ValleyNetworkRules.Local(this) || Time.timeScale <= 0
                || ValleyInventory.BlocksInput || ValleyItemPickup.BlocksAttackFor(this)
                || SkillWindow.BlocksGameplayInput || GameSettingsWindow.BlocksGameplayInput
                || EconomyWindow.BlocksInput || StoryBook.BlocksInput || BossCinematicUI.Hidden
                || SeasonLoadingScreen.IsLoading) return false;
            return true;
        }

        // 방장의 원격 플레이어 검증은 로컬 메뉴·입력 활성 상태와 분리합니다.
        internal bool CanStartState(bool allowAirborne = false) => bodyAnimation && bodyAnimation.isActiveAndEnabled && motor && health
            && !health.Dead && motor.isActiveAndEnabled && motor.UsesValleyControls && !bodyAnimation.IsBarking && !bodyAnimation.IsBambooShoving
            && !bodyAnimation.IsAxeHookCasting
            && (allowAirborne || motor.Grounded || motor.IsDashing) && !motor.Crouching && !motor.IsKnockedBack && !motor.IsMantling
            && (!combat || !combat.IsAttacking) && (!potionUse || !potionUse.IsDrinking);

        public bool TryPreview()
        {
            // 발을 짚는 예고 자세는 정지했을 때만 쓰고, 이동 중에는 기존 보행·대시를 유지합니다.
            if (!CanStartSkill()) return false;
            return PlayAnticipation(0);
        }

        internal bool PlayAnticipation(float age)
        {
            if (!bodyAnimation || !motor || motor.IsDashing || motor.MoveInput.sqrMagnitude > .01f
                || Vector3.ProjectOnPlane(motor.LocomotionVelocity, Vector3.up).sqrMagnitude > .09f) return false;
            return bodyAnimation.TryPlayCastAnticipation(age);
        }
    }
}
