using UnityEngine;
using UnityEngine.UI;

namespace DogLife
{
    // 병·입 기준점·지속시간 UI는 Hierarchy에서 만들고 참조만 연결합니다.
    [DisallowMultipleComponent, DefaultExecutionOrder(-50)]
    public sealed class ValleyPotionUse : MonoBehaviour
    {
        public ValleyInventory inventoryUI;
        public PlayerSpiritVisual spirit;
        public ShibaParticleAnimation bodyAnimation;
        public Camera viewCamera;
        public Transform heldPotion, bottleMouth, bottleCentre, mouthAnchor;
        public CanvasGroup effectGroup;
        public Image effectFill;
        public Vector3 idleOffset = new Vector3(1.24f, .42f, .24f);
        [Min(.3f)] public float drinkDuration = 1.05f;
        [Min(.1f)] public float recoveryDuration = 5f;
        public int SelectedSlot { get; private set; } = -1;
        public bool IsHolding => SelectedSlot >= 0;
        public bool IsDrinking { get; private set; }
        public float DrinkPoseWeight => IsDrinking
            ? Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.15f, .48f, DrinkProgress))
                * (1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.77f, 1, DrinkProgress))) : 0;
        float DrinkProgress => Mathf.Clamp01((Time.time - drinkStarted) / Mathf.Max(.3f, drinkDuration));
        PlayerInventory inventory;
        PlayerMotor motor;
        BasicWeaponCombat combat;
        string selectedId, weaponBeforeSelection;
        float drinkStarted;
        bool consumed;
        Vector3 mouthLocal, centreLocal;

        bool CanControl => ValleyNetworkRules.Active && ValleyNetworkRules.Actor(this) && ValleyNetworkRules.Actor(this).Ready
            ? !inventoryUI.health.Dead : OfflineCanControl;
        bool OfflineCanControl => inventoryUI && inventoryUI.health && !inventoryUI.health.Dead
            && inventoryUI.weapons && inventoryUI.weapons.isActiveAndEnabled && inventoryUI.weapons.readInput
            && Time.timeScale > 0 && Cursor.lockState == CursorLockMode.Locked
            && !ValleyInventory.BlocksInput && !SkillWindow.BlocksGameplayInput
            && !GameSettingsWindow.BlocksGameplayInput && !EconomyWindow.BlocksInput
            && !StoryBook.BlocksInput && !BossCinematicUI.Hidden && !SeasonLoadingScreen.IsLoading;

        void Awake()
        {
            inventory = GetComponent<PlayerInventory>(); motor = GetComponent<PlayerMotor>();
            combat = GetComponent<BasicWeaponCombat>();
            if (heldPotion && bottleMouth && bottleCentre)
            {
                mouthLocal = heldPotion.InverseTransformPoint(bottleMouth.position);
                centreLocal = heldPotion.InverseTransformPoint(bottleCentre.position);
                heldPotion.gameObject.SetActive(false);
            }
            if (effectGroup) effectGroup.alpha = 0;
        }
        void OnEnable()
        {
            if (inventory)
            {
                inventory.Changed += OnInventoryChanged;
                inventory.QuickSlotSelected += OnWeaponSelected;
            }
            if (motor) motor.Dashed += OnDash;
        }
        void OnDisable()
        {
            if (inventory)
            {
                inventory.Changed -= OnInventoryChanged;
                inventory.QuickSlotSelected -= OnWeaponSelected;
            }
            if (motor) motor.Dashed -= OnDash;
            Deselect();
            if (effectGroup) effectGroup.alpha = 0;
        }
        void OnWeaponSelected(int slot) { Deselect(); }
        void OnDash()
        {
            // 프레임이 길어져도 대시 시작 순간에 취소해 마시기 전 소모를 막습니다.
            if (IsDrinking) Deselect();
        }
        void OnInventoryChanged()
        {
            if (IsHolding && inventory.EquippedInstanceId != weaponBeforeSelection) Deselect();
        }
        void Update()
        {
            if (IsHolding && (!inventoryUI || !inventoryUI.health || inventoryUI.health.Dead)) Deselect();
            if (IsDrinking && (!CanControl || motor.IsDashing || motor.IsKnockedBack || motor.IsMantling)) Deselect();
            if (IsHolding && !consumed && inventoryUI.PotionSlotInstanceId(SelectedSlot) != selectedId) Deselect();
            if (CanControl && ValleyNetworkRules.Local(this) && OfflineCanControl)
            {
                // 무기 키는 이미 선택된 무기 칸이어도 물약 들기를 해제합니다.
                if (Input.GetKeyDown(KeyCode.Alpha1) || Input.GetKeyDown(KeyCode.Alpha2)
                    || Input.GetKeyDown(KeyCode.Keypad1) || Input.GetKeyDown(KeyCode.Keypad2)) Deselect();
                if (Input.GetKeyDown(KeyCode.Alpha3) || Input.GetKeyDown(KeyCode.Keypad3)) SelectSlot(0);
                else if (Input.GetKeyDown(KeyCode.Alpha4) || Input.GetKeyDown(KeyCode.Keypad4)) SelectSlot(1);
                else if (Input.GetKeyDown(KeyCode.Alpha5) || Input.GetKeyDown(KeyCode.Keypad5)) SelectSlot(2);
                if (IsHolding && Input.GetMouseButtonDown(0)) TryDrink();
            }
            if (!IsDrinking) return;
            // 병이 입에 닿고 기울어진 뒤에만 소모·회복을 확정합니다.
            if (!consumed && DrinkProgress >= .68f)
            {
                if (ValleyNetworkRules.CanDamage && !inventoryUI.TryUsePotionSlot(SelectedSlot, selectedId, recoveryDuration, out _))
                { Deselect(); return; }
                consumed = true;
            }
            if (DrinkProgress >= 1) Deselect();
        }
        public bool SelectSlot(int slot)
        {
            var net=ValleyNetworkRules.Actor(this); if(net&&net.Request(ValleyNetworkActor.Command.Potion,x:slot))return false;
            if (!CanControl || IsDrinking || slot < 0 || slot > 2 || inventoryUI.PotionCountInSlot(slot) <= 0
                || motor.BarkMovementLocked || motor.IsDashing || motor.IsKnockedBack || motor.IsMantling || !heldPotion) return false;
            SelectedSlot = slot; selectedId = inventoryUI.PotionSlotInstanceId(slot);
            weaponBeforeSelection = inventory.EquippedInstanceId; consumed = false;
            if (combat) combat.Cancel();
            return true;
        }
        public bool TryDrink()
        {
            var net=ValleyNetworkRules.Actor(this); if(net&&net.Request(ValleyNetworkActor.Command.Drink))return false;
            if (!IsHolding || IsDrinking || !CanControl || motor.BarkMovementLocked || motor.IsDashing || motor.IsKnockedBack || motor.IsMantling
                || !inventoryUI.CanUsePotionSlot(SelectedSlot, selectedId, recoveryDuration, out _)) return false;
            IsDrinking = true; consumed = false; drinkStarted = Time.time;
            return true;
        }
        public void Deselect()
        {
            SelectedSlot = -1; selectedId = null; IsDrinking = consumed = false;
            if (heldPotion && heldPotion.gameObject.activeSelf) heldPotion.gameObject.SetActive(false);
        }
        internal void UpdatePresentation()
        {
            if (!heldPotion || !mouthAnchor || !spirit) return;
            bool visible = IsHolding && spirit.isActiveAndEnabled && !motor.IsDashing
                && !(inventoryUI.health && inventoryUI.health.Dead) && (!IsDrinking || DrinkProgress < .87f);
            if (heldPotion.gameObject.activeSelf != visible) heldPotion.gameObject.SetActive(visible);
            if (!visible) return;
            var forward = spirit.SwordFacing;
            var right = viewCamera ? viewCamera.transform.right : Vector3.Cross(Vector3.up, forward);
            var idle = spirit.SwordCentre + right.normalized * idleOffset.x + Vector3.up * idleOffset.y
                + forward * idleOffset.z + Vector3.up * (.025f * Mathf.Sin(Time.time * 2.6f));
            var rotation = Quaternion.LookRotation(forward);
            var scale = heldPotion.lossyScale;
            var position = idle - rotation * Vector3.Scale(scale, centreLocal);
            if (IsDrinking)
            {
                var mouth = bodyAnimation ? bodyAnimation.AnimatedMouthPosition(mouthAnchor.position) : mouthAnchor.position;
                float approach = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0, .38f, DrinkProgress));
                float tilt = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.27f, .60f, DrinkProgress));
                rotation *= Quaternion.Euler(-108f * tilt, 0, 0);
                var drink = mouth - rotation * Vector3.Scale(scale, mouthLocal);
                position = Vector3.Lerp(position, drink, approach)
                    + Vector3.up * (Mathf.Sin(approach * Mathf.PI) * .13f);
            }
            heldPotion.SetPositionAndRotation(position, rotation);
        }
        void LateUpdate()
        {
            if (!effectGroup || !effectFill || !inventoryUI || !inventoryUI.economy) return;
            bool visible = inventoryUI.economy.HealingPotionEffectRemaining > 0 && !inventoryUI.health.Dead
                && !BossCinematicUI.Hidden && !StoryBook.BlocksInput && !SeasonLoadingScreen.IsLoading;
            effectGroup.alpha = visible ? 1 : 0;
            // Inspector의 정사각형 Radial360 이미지만 갱신하며 숫자는 만들지 않습니다.
            effectFill.fillAmount = visible ? inventoryUI.economy.HealingPotionEffectProgress : 0;
        }
    }
}
