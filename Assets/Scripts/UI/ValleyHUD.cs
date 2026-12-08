using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace DogLife
{
    // 디자인과 참조는 Hierarchy/Inspector에 보관하고 이 컴포넌트는 상태만 갱신합니다.
    public sealed partial class ValleyHUD : MonoBehaviour
    {
        [Header("게임 상태")]
        public CombatHealth playerHealth, bossHealth;
        public ValleyMana mana;
        public PlayerMotor motor;
        public PlayerInventory inventory;
        public RunEconomy economy;
        public ForestGuardianEncounter encounter;
        public Transform player, view;
        [Header("하단 HUD")]
        public CanvasGroup hudGroup, dashGroup, bossGroup;
        [Header("보호막 체력")]
        public CombatShield playerShield;
        [Header("체력·마나와 장착 슬롯")]
        public RawImage liquid;
        public Text healthValue, manaValue, dashValue;
        public Text[] potionCounts;
        public RawImage weaponOne, weaponTwo;
        public RawImage[] potionImages;
        public ValleyInventory itemPresentation;
        public ValleyPotionUse potionUse;
        public CanvasGroup weaponOneGroup, weaponTwoGroup;
        public Text qSkill, eSkill;
        public Image qSkillIcon, eSkillIcon;
        public Sprite whirlwindIcon, barkIcon;
        public Sprite swordEnhancementIcon;
        public Sprite axeEnhancementIcon;
        public Sprite bambooCageIcon, bambooShoveIcon, axeHookIcon;
        public Sprite summonHeadbuttIcon, furyIcon;
        ValleySplitBlades splitBlades;
        ValleyActiveSkills displayedSkills;
        bool skillIconsReady;
        // 십자 모양과 중앙 배치는 Hierarchy에 두고 게임 조작 중에만 표시합니다.
        public GameObject crosshair;
        [Header("보스")]
        public RectTransform bossFill, bossTrail;
        [Header("지도와 나침반")]
        public Camera mapCamera;
        public RawImage mapImage;
        public RectTransform mapPanel, mapMarker, compassStrip;
        public CanvasGroup mapOverlayGroup;
        public RawImage mapOverlayImage;
        public RectTransform mapOverlayMarker;
        public KeyCode mapKey = KeyCode.M;
        public float compassPixelsPerDegree = 2;
        Material runtimeLiquid, sourceLiquid;
        float healthDisplay, manaDisplay, shieldDisplay, bossDisplay = 1, bossDelayed = 1, trailWait;
        float waveKick, previousHealth = -1, previousShield = -1;
        int lastHealth = -1, lastMana = -1, lastDash = -1;
        readonly int[] lastPotions = { -1, -1, -1 };
        bool mapReady, mapOpen;
        public bool IsMapOpen => mapOpen;
        InventoryWeapon lastOne, lastTwo;
        static readonly int HealthFill = Shader.PropertyToID("_HealthFill");
        static readonly int ManaFill = Shader.PropertyToID("_ManaFill");
        static readonly int ShieldFill = Shader.PropertyToID("_ShieldFill");
        static readonly int FlowTime = Shader.PropertyToID("_FlowTime");
        static readonly int Agitation = Shader.PropertyToID("_Agitation");

        void Awake()
        {
            if (motor) splitBlades = motor.GetComponent<ValleySplitBlades>();
            InitializeSkillCooldowns();
            // 지도는 Hierarchy의 별도 오버레이로 표시하며 기본 미니맵 크기는 유지합니다.
            if (mapOverlayGroup) mapOverlayGroup.alpha = 0;
            // 원본 머티리얼을 오염시키지 않고 HUD 인스턴스만 출렁이게 합니다.
            if (liquid && liquid.material)
            {
                sourceLiquid = liquid.material;
                runtimeLiquid = new Material(sourceLiquid);
                liquid.material = runtimeLiquid;
                runtimeLiquid.SetFloat(ShieldFill, 0);
            }
            if (bossGroup) bossGroup.alpha = 0;
            if (dashGroup) dashGroup.alpha = 0;
        }

        void PaintSkill(Text label, Image icon, ValleyActiveSkill skill)
        {
            // 그림과 원형 마스크는 Hierarchy에 두고 장착 상태만 바꿉니다.
            var sprite = skill == ValleyActiveSkill.Whirlwind ? whirlwindIcon
                : skill == ValleyActiveSkill.SplitBlades ? summonHeadbuttIcon
                : skill == ValleyActiveSkill.DefiantBark ? (ValleyCharacterProfile.Load()?.characterId == "panda" ? axeEnhancementIcon : swordEnhancementIcon)
                : skill == ValleyActiveSkill.BambooCage ? bambooCageIcon
                : skill == ValleyActiveSkill.BambooShove ? bambooShoveIcon
                : skill == ValleyActiveSkill.AxeHook ? axeHookIcon
                : skill == ValleyActiveSkill.Fury ? furyIcon : null;
            bool illustrated = icon && sprite;
            if (icon)
            {
                icon.sprite = illustrated ? sprite : null;
                // 로비와 같은 원본 색으로 그려 이중으로 붉게 물들지 않게 합니다.
                icon.color = Color.white;
                icon.enabled = illustrated;
            }
            if (label) label.text = illustrated ? "" : ValleyActiveSkills.Label(skill);
        }
        IEnumerator Start()
        {
            if(!ValleyNetworkRules.Local(this))yield break;
            // 인벤토리와 HUD가 같은 실제 영혼 무기·회복 물약 그림을 공유합니다.
            if (itemPresentation && potionImages != null)
                foreach (var image in potionImages)
                    if (image) itemPresentation.PaintIcon(image, "healing-potion", new Vector2(50, 70));
            // 지도는 시작할 때 한 번만 그립니다. 매 프레임 추가 카메라 렌더는 하지 않습니다.
            if (mapCamera)
            {
                mapCamera.enabled = true;
                yield return new WaitForEndOfFrame();
                mapCamera.enabled = false;
                mapReady = true;
            }
            healthDisplay = playerHealth ? Mathf.Clamp01(playerHealth.Current / Mathf.Max(1, playerHealth.maxHealth)) : 0;
            manaDisplay = mana ? Mathf.Clamp01(mana.Current / Mathf.Max(1, mana.maximum)) : 0;
        }
        void LateUpdate()
        {
            float dt = Time.unscaledDeltaTime;
            bool hidden = BossCinematicUI.Hidden || SeasonLoadingScreen.IsLoading || StoryBook.IsOpen;
            if (hudGroup) hudGroup.alpha = hidden ? 0 : 1;
            float hp = playerHealth ? Mathf.Clamp01(playerHealth.Current / Mathf.Max(1, playerHealth.maxHealth)) : 0;
            float mp = mana ? Mathf.Clamp01(mana.Current / Mathf.Max(1, mana.maximum)) : 0;
            // 보호막은 최대 체력에 대한 잔량으로 체력 구슬 안에 겹쳐 표시합니다.
            float shield = playerShield && playerShield.isActiveAndEnabled ? playerShield.Amount : 0;
            float shieldRatio = playerHealth ? Mathf.Clamp01(shield / Mathf.Max(1, playerHealth.maxHealth)) : 0;
            if (previousHealth >= 0 && Mathf.Abs(hp - previousHealth) > .001f) waveKick = 1;
            if (previousShield >= 0 && Mathf.Abs(shieldRatio - previousShield) > .001f) waveKick = 1;
            previousHealth = hp;
            previousShield = shieldRatio;
            healthDisplay = Mathf.Lerp(healthDisplay, hp, 1 - Mathf.Exp(-dt * 9));
            manaDisplay = Mathf.Lerp(manaDisplay, mp, 1 - Mathf.Exp(-dt * 9));
            shieldDisplay = shield > 0 ? Mathf.Lerp(shieldDisplay, shieldRatio, 1 - Mathf.Exp(-dt * 15)) : 0;
            waveKick = Mathf.MoveTowards(waveKick, 0, dt * 1.8f);
            if (runtimeLiquid)
            {
                runtimeLiquid.SetFloat(HealthFill, healthDisplay);
                runtimeLiquid.SetFloat(ManaFill, manaDisplay);
                runtimeLiquid.SetFloat(ShieldFill, shieldDisplay);
                runtimeLiquid.SetFloat(FlowTime, Time.unscaledTime);
                runtimeLiquid.SetFloat(Agitation, waveKick + (motor && motor.IsDashing ? .5f : 0));
            }
            SetInteger(healthValue, playerHealth ? Mathf.CeilToInt(playerHealth.Current) : 0, ref lastHealth);
            SetInteger(manaValue, mana ? Mathf.CeilToInt(mana.Current) : 0, ref lastMana);
            // 인벤토리의 위→아래 세 칸을 HUD의 왼쪽→오른쪽 세 칸에 그대로 보여줍니다.
            for (int slot = 0; slot < lastPotions.Length; slot++)
            {
                int count = itemPresentation ? itemPresentation.PotionCountInSlot(slot) : 0;
                if (potionCounts != null && slot < potionCounts.Length && potionCounts[slot] && lastPotions[slot] != count)
                    potionCounts[slot].text = count > 0 ? count.ToString() : "";
                if (potionImages != null && slot < potionImages.Length && potionImages[slot])
                {
                    potionImages[slot].enabled = count > 0;
                    // 현재 든 물약 칸만 밝게 남겨 키 선택 결과를 HUD에서도 구분합니다.
                    float brightness = potionUse && potionUse.IsHolding && potionUse.SelectedSlot != slot ? .5f : 1f;
                    potionImages[slot].color = new Color(brightness, brightness, brightness, 1);
                }
                lastPotions[slot] = count;
            }
            UpdateWeapons();
            if (splitBlades)
            {
                var skills = splitBlades.EquippedSkills;
                if (!skillIconsReady || skills.q != displayedSkills.q) PaintSkill(qSkill, qSkillIcon, skills.q);
                if (!skillIconsReady || skills.e != displayedSkills.e) PaintSkill(eSkill, eSkillIcon, skills.e);
                displayedSkills = skills;
                skillIconsReady = true;
            }
            UpdateSkillCooldowns();
            float dash = motor ? motor.DashRemaining : 0;
            if (dashGroup) dashGroup.alpha = Mathf.MoveTowards(dashGroup.alpha, dash > 0 ? 1 : 0, dt * 8);
            int tenth = Mathf.CeilToInt(dash * 10);
            if (dashValue && lastDash != tenth) { lastDash = tenth; dashValue.text = dash > 0 ? (tenth * .1f).ToString("0.0") + "초" : ""; }

            // 감지/추적 여부와 무관하게 '보스 지형 안'에 있을 때만 체력바를 보여줍니다.
            bool inArena = encounter && player && encounter.Contains(player.position) && bossHealth && !bossHealth.Dead && playerHealth && !playerHealth.Dead;
            if (bossGroup) bossGroup.alpha = Mathf.MoveTowards(bossGroup.alpha, inArena && !hidden ? 1 : 0, dt * 7);
            float boss = bossHealth ? Mathf.Clamp01(bossHealth.Current / Mathf.Max(1, bossHealth.maxHealth)) : 0;
            if (boss < bossDisplay - .0001f) trailWait = Time.unscaledTime + .25f;
            if (boss > bossDisplay || !inArena) bossDelayed = boss;
            bossDisplay = boss;
            if (Time.unscaledTime >= trailWait) bossDelayed = Mathf.MoveTowards(bossDelayed, boss, dt * .45f);
            SetFill(bossFill, boss); SetFill(bossTrail, bossDelayed);
            if ((mapMarker || mapOverlayMarker) && player && mapCamera)
            {
                // 카메라의 실제 투영을 사용해 지도 종횡비가 달라도 위치가 맞습니다.
                var projected = mapCamera.WorldToViewportPoint(player.position);
                var uv = new Vector2(Mathf.Clamp01(projected.x), Mathf.Clamp01(projected.y));
                if (mapMarker) mapMarker.anchorMin = mapMarker.anchorMax = uv;
                if (mapOverlayMarker)
                {
                    mapOverlayMarker.anchorMin = mapOverlayMarker.anchorMax = uv;
                    // 큰 지도의 흰 점은 내 위치, 위쪽 화살표는 카메라가 바라보는 방향입니다.
                    Vector3 forward = Vector3.ProjectOnPlane(view ? view.forward : player.forward, Vector3.up);
                    Vector3 heading = mapCamera.WorldToViewportPoint(player.position + forward) - projected;
                    if (heading.sqrMagnitude > .000001f)
                        mapOverlayMarker.localRotation = Quaternion.Euler(0, 0, -Mathf.Atan2(heading.x, heading.y) * Mathf.Rad2Deg);
                }
            }
            // 전투·이동·커서는 건드리지 않고 M으로 지도만 켜고 끕니다.
            bool mapBlocked = hidden || SkillWindow.BlocksGameplayInput || (playerHealth && playerHealth.Dead);
            if (mapBlocked) SetMapOpen(false);
            else if (Input.GetKeyDown(mapKey)) SetMapOpen(!mapOpen);
            if (mapOverlayGroup)
                mapOverlayGroup.alpha = mapBlocked ? 0 : Mathf.MoveTowards(mapOverlayGroup.alpha, mapOpen ? 1 : 0, dt * 8);
            if (mapOverlayImage) mapOverlayImage.enabled = mapReady;
            if (mapImage) mapImage.enabled = mapReady;
            if (compassStrip && view)
            {
                float heading = Mathf.DeltaAngle(0, view.eulerAngles.y);
                compassStrip.anchoredPosition = new Vector2(-heading * compassPixelsPerDegree, 0);
            }
            if (crosshair)
            {
                bool show = !hidden && playerHealth && !playerHealth.Dead && !mapOpen
                    && !ValleyInventory.IsOpen && !SkillWindow.BlocksGameplayInput
                    && !GameSettingsWindow.BlocksGameplayInput && !EconomyWindow.BlocksInput
                    && Time.timeScale > 0 && Cursor.lockState == CursorLockMode.Locked;
                if (crosshair.activeSelf != show) crosshair.SetActive(show);
            }
        }
        public void SetMapOpen(bool value)
        {
            // 인벤토리나 연출 중에는 겹쳐 열리지 않으며 일시정지 상태도 변경하지 않습니다.
            mapOpen = value && mapReady && !SkillWindow.BlocksGameplayInput && !BossCinematicUI.Hidden
                && !(playerHealth && playerHealth.Dead);
        }
        void UpdateWeapons()
        {
            if (!inventory) return;
            var one = inventory.FindInstance(inventory.SlotInstanceId(0));
            var two = inventory.FindInstance(inventory.SlotInstanceId(1));
            SetWeapon(weaponOne, one, ref lastOne); SetWeapon(weaponTwo, two, ref lastTwo);
            bool holdingPotion = potionUse && potionUse.IsHolding;
            if (weaponOneGroup) weaponOneGroup.alpha = !holdingPotion && inventory.ActiveSlot == 0 ? 1 : .5f;
            if (weaponTwoGroup) weaponTwoGroup.alpha = !holdingPotion && inventory.ActiveSlot == 1 ? 1 : .5f;
        }
        void SetWeapon(RawImage image, InventoryWeapon item, ref InventoryWeapon previous)
        {
            if (!image) return;
            image.enabled = item;
            if (item == previous) return;
            previous = item;
            if (!item) return;
            if (itemPresentation)
            {
                for (int i = 0; i < inventory.OwnedWeapons.Count; i++)
                    if (inventory.OwnedWeapons[i] == item)
                    { itemPresentation.PaintIcon(image, inventory.GetInstanceId(i), new Vector2(66, 74)); return; }
            }
            // 공용 무기 데이터는 유지하고 이 게임의 HUD에만 전용 아이콘을 씁니다.
            int cell;
            switch (item.weaponCategory)
            {
                case InventoryWeapon.WeaponCategory.Spear: cell = 1; break;
                case InventoryWeapon.WeaponCategory.Dagger: cell = 2; break;
                case InventoryWeapon.WeaponCategory.Axe: cell = 3; break;
                case InventoryWeapon.WeaponCategory.Bow: cell = 4; break;
                case InventoryWeapon.WeaponCategory.Boomerang: cell = 5; break;
                default: cell = 0; break;
            }
            image.uvRect = new Rect((cell % 3) / 3f, 1 - (cell / 3 + 1) / 3f, 1 / 3f, 1 / 3f);
        }
        static void SetInteger(Text text, int number, ref int previous)
        { if (text && previous != number) { previous = number; text.text = number.ToString(); } }
        static void SetFill(RectTransform rect, float amount)
        { if (rect) { var max = rect.anchorMax; max.x = amount; rect.anchorMax = max; } }
        void OnDisable()
        {
            if (crosshair) crosshair.SetActive(false);
            shieldDisplay = 0;
            if (runtimeLiquid) runtimeLiquid.SetFloat(ShieldFill, 0);
        }
        void OnDestroy()
        {
            if (liquid) liquid.material = sourceLiquid;
            if (runtimeLiquid) Destroy(runtimeLiquid);
        }
    }
}
