using UnityEngine;

namespace DogLife
{
    // 솔로 테스트용 입력만 연결합니다. 무기, 피해 판정, 자원 소모는 실행하지 않습니다.
    [DisallowMultipleComponent]
    public sealed class ValleyCastAnimationPreview : MonoBehaviour
    {
        public ShibaParticleAnimation bodyAnimation;
        public PlayerMotor motor;
        public CombatHealth health;
        public BasicWeaponCombat combat;
        public ValleyPotionUse potionUse;
        public KeyCode previewKey = KeyCode.Q;
        [Tooltip("플레이 중 체크하면 Q와 같은 동작을 한 번 미리 봅니다.")]
        public bool playOnce;

        void Update()
        {
            bool requested = playOnce;
            playOnce = false;
            if (Input.GetKeyDown(previewKey)) requested = true;
            if (requested) TryPreview();
        }

        public bool TryPreview()
        {
            if (!bodyAnimation || !motor || !health || health.Dead || !motor.isActiveAndEnabled
                || !motor.UsesValleyControls || ValleyNetworkRules.Active || !motor.readInput
                || Time.timeScale <= 0 || Cursor.lockState != CursorLockMode.Locked
                || !motor.Grounded || motor.MoveInput.sqrMagnitude > .01f
                || Vector3.ProjectOnPlane(motor.LocomotionVelocity, Vector3.up).sqrMagnitude > .09f
                || (combat && combat.IsAttacking) || (potionUse && potionUse.IsDrinking)
                || ValleyInventory.BlocksInput || ValleyItemPickup.BlocksAttackFor(this)
                || SkillWindow.BlocksGameplayInput || GameSettingsWindow.BlocksGameplayInput
                || EconomyWindow.BlocksInput || StoryBook.BlocksInput || BossCinematicUI.Hidden
                || SeasonLoadingScreen.IsLoading) return false;
            return bodyAnimation.TryPlayCastAnticipation();
        }
    }
}
