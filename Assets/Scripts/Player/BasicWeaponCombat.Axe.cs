using UnityEngine;

namespace DogLife
{
    public sealed partial class BasicWeaponCombat
    {
        [Tooltip("SpringValley에서만 연결하는 부유 도끼 프리팹")]
        public ValleyFloatingAxe floatingAxePrefab;
        ValleyFloatingAxe floatingAxe;
        bool spiritAxe;
        float axeHitPause;
        bool axeContactThisStrike;
        internal bool GuidedAxe => spiritAxe;
        const float AxeLinkGrace = .42f;

        void QueueAxe()
        {
            // 누르고 있는 것만으로 반복하지 않고 다음 클릭 한 번만 예약합니다.
            if (Time.time < endsAt) queued = true;
            else
            {
                if (floatingAxe && floatingAxe.Attacking) floatingAxe.Tick(floatingAxe.Duration(step), direction);
                Begin(Time.time <= endsAt + AxeLinkGrace && step < ValleyFloatingAxe.ComboCount - 1 ? step + 1 : 0);
            }
        }

        bool EnsureAxe(PlayerSpiritVisual spirit)
        {
            if (!floatingAxePrefab || !spirit) return false;
            if (!floatingAxe) floatingAxe = Instantiate(floatingAxePrefab, transform);
            floatingAxe.ShowEquipped(spirit, inventory.EquippedWeapon);
            return true;
        }

        internal ValleyFloatingAxe AcquireAxeForSkill(PlayerSpiritVisual spirit)
        {
            // 별도 도끼를 복제하지 않고 현재 장착 표현의 소유권만 스킬에 넘깁니다.
            Cancel();
            return EnsureAxe(spirit) ? floatingAxe : null;
        }

        void BeginAxe()
        {
            if (!EnsureAxe(swordSpirit)) { Cancel(); return; }
            axeHitPause = 0; axeContactThisStrike = false;
            // 몸은 이동 자세를 유지하고 무기만 회전합니다. 캠페인 도끼 클립은 바꾸지 않습니다.
            upperBodyAttack = true;
            endsAt = started + floatingAxe.Duration(step) / AttackSpeed;
            weapons.BeginSweptMelee();
            floatingAxe.Begin(step, direction, weapons, item);
        }

        void UpdateAxe()
        {
            if (!floatingAxe) { Cancel(); return; }
            // 월드 시간을 멈추지 않고 이 도끼의 공격 시계만 짧게 정지합니다.
            if (axeHitPause > 0)
            {
                float pause = Mathf.Min(Time.deltaTime, axeHitPause);
                started += pause; endsAt += pause; axeHitPause -= pause;
                if (axeHitPause > 0) return;
            }
            float age = AttackElapsed;
            if (!struck)
            {
                weapons.RefreshAimDirection();
                direction = weapons.AimDirection;
                if (age >= floatingAxe.Windup(step))
                {
                    struck = true;
                    weapons.NotifyRelicAttack();
                    GameAudio.WeaponAttack(item, FinishingStep ? 2 : 0, transform.position);
                    StrikePerformed?.Invoke(direction, 0);
                }
            }
            if (floatingAxe.Attacking) floatingAxe.Tick(age, direction);
            // 다음 입력이 예약됐으면 1타 후딜에서 멈추지 않고 감아 올리는 동작으로 관성을 넘깁니다.
            if (queued && !FinishingStep && axeHitPause <= 0 && age >= floatingAxe.Windup(step) + floatingAxe.cuts[step])
            { Begin(step + 1); return; }
            if (Time.time < endsAt) return;
            if (queued) Begin(step < ValleyFloatingAxe.ComboCount - 1 ? step + 1 : 0);
            else
            {
                // 연결 유예 중에는 1타 끝 자세를 유지해 기본 위치로 되돌아갔다가 다시 튀지 않게 합니다.
                if (FinishingStep || Time.time > endsAt + AxeLinkGrace) EndAttack(true);
            }
        }

        internal void AxeContactFeedback(bool heavy)
        {
            if (!floatingAxePrefab || axeContactThisStrike) return;
            axeContactThisStrike = true;
            if (GuidedAxe) axeHitPause = heavy ? .09f : .055f;
            if (!ValleyNetworkRules.Local(this)) return;
            var view = Camera.main;
            var camera = view ? view.GetComponent<PlayerCamera>() : null;
            if (camera) camera.AddImpactShake(heavy ? .16f : .095f, heavy ? .23f : .16f);
        }

        internal void UpdateEquippedSpiritAxe(PlayerSpiritVisual spirit)
        {
            bool visible = floatingAxePrefab && isActiveAndEnabled && spirit && spirit.isActiveAndEnabled
                && inventory && inventory.EquippedWeapon
                && inventory.EquippedWeapon.weaponCategory == InventoryWeapon.WeaponCategory.Axe
                && weapons && weapons.isActiveAndEnabled && !weapons.BambooShoving
                && motor && motor.isActiveAndEnabled && !motor.IsDashing && !motor.IsKnockedBack
                && !(potionUse && potionUse.IsHolding) && !(health && health.Dead);
            if (!visible) { HideEquippedSpiritAxe(); return; }
            if (EnsureAxe(spirit)) floatingAxe.Draw();
        }

        internal void HideEquippedSpiritAxe()
        { if (floatingAxe) floatingAxe.Stow(); }
    }
}
