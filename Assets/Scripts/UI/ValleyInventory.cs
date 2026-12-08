using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DogLife
{
    // 창·슬롯·미리보기는 Hierarchy에 저장합니다. 여기서는 입력과 보유 상태만 갱신합니다.
    public sealed partial class ValleyInventory : MonoBehaviour
    {
        public GameObject windowRoot;
        public Canvas canvas;
        public PlayerInventory inventory;
        public RunEconomy economy;
        public CombatHealth health;
        public PlayerMotor motor;
        public PlayerWeapons weapons;
        public PlayerCamera playerCamera;
        public RectTransform grid, dragGhost;
        public RawImage dragIcon;
        public ValleyInventoryItem[] cards, weaponSlots;
        public ValleyInventoryItem[] potionSlots;
        public Texture2D itemAtlas;
        // SpringValley 전용 그림이며 원본 DogLife 무기 데이터는 바꾸지 않습니다.
        public Sprite axeIcon;
        public Text healthText, damageText, speedText, capacityText, tooltip;
        public CanvasGroup tooltipGroup;
        public Camera previewCamera;
        public Transform previewModel;
        // Tab은 소지품, M은 별도의 반투명 지도에 사용합니다.
        public KeyCode openKey = KeyCode.Tab;
        public KeyCode potionKey = KeyCode.Alpha3;
        public int columns = 11, rows = 6;
        public Vector2 cellSize = new Vector2(58, 49);
        public static ValleyInventory Instance { get; private set; }
        public static bool IsOpen => Instance && Instance.opened;
        public static bool BlocksInput => IsOpen || ValleyCorpseWindow.BlocksInput || Time.frameCount == consumedFrame;
        static int consumedFrame = -1;
        readonly Dictionary<string, Vector2Int> positions = new Dictionary<string, Vector2Int>();
        readonly List<string> ids = new List<string>();
        // 무기는 인스턴스마다 한 장, 회복 물약만 별도 묶음 ID로 최대 3개를 보관합니다.
        sealed class PotionStack
        {
            public string id;
            public int count;
        }
        const int PotionStackLimit = 3;
        readonly List<PotionStack> potionStacks = new List<PotionStack>();
        const int PotionSlotCount = 3;
        readonly string[] equippedPotionIds = new string[PotionSlotCount];
        bool potionLoadoutInitialized;
        public string PotionSlotInstanceId(int slot) => slot >= 0 && slot < PotionSlotCount ? equippedPotionIds[slot] : null;
        public int PotionCountInSlot(int slot) => FindPotionStack(PotionSlotInstanceId(slot))?.count ?? 0;
        int nextPotionStackId, displayedPotionTotal = -1;
        bool opened, weaponInput, cameraInput, cursorVisible;
        float nextPreview;
        float displayedHealth = float.NaN, displayedMaxHealth = float.NaN;
        CursorLockMode cursorMode;
        ValleyInventoryItem dragged;
        string draggingId;
        const string PotionId = "healing-potion";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetState() { Instance = null; consumedFrame = -1; }
        void Awake() { if(!lobbyMode && ValleyNetworkRules.Local(this))Instance = this; }
        void Start()
        {
            // 로비는 전용 창이 열림/닫힘을 관리하며 인게임 단축키를 등록하지 않습니다.
            if (lobbyMode) { if (inventory) inventory.Changed += Refresh; return; }
            windowRoot.SetActive(false);
            dragGhost.gameObject.SetActive(false);
            if (tooltipGroup) tooltipGroup.alpha = 0;
            if (inventory) inventory.Changed += Refresh;
            Refresh();
            InitializeSoloLoadout();
        }
        void Update()
        {
            if (lobbyMode) return;
            if (soloLoadoutInitialized && Time.unscaledTime >= nextLoadoutCache) CacheSoloLoadout();
            if(!ValleyNetworkRules.Local(this))return;
            // 실시간 소지품 창은 사망·연출 전환 시 닫아 이후 화면에 남지 않게 합니다.
            if (opened && ((health && health.Dead) || BossCinematicUI.Hidden || StoryBook.BlocksInput || SeasonLoadingScreen.IsLoading)) Close();
            if (economy && economy.HealingPotions != displayedPotionTotal) Refresh();
            if (opened) RefreshHealth();
            if (Input.GetKeyDown(openKey) && !ValleyCorpseWindow.BlocksInput && !GameSettingsWindow.BlocksGameplayInput && !EconomyWindow.BlocksInput)
                SetOpen(!opened);
            else if (opened && Input.GetKeyDown(KeyCode.Escape)) Close();
            // 3·4·5 선택과 좌클릭 사용은 플레이어의 물약 동작 컴포넌트에서 처리합니다.
            if (opened && previewCamera && Time.unscaledTime >= nextPreview)
            {
                // 닫힌 인벤토리는 추가 렌더링을 하지 않습니다.
                nextPreview = Time.unscaledTime + 1f / 30;
                previewCamera.Render();
            }
        }
        public void Close()
        {
            // 어느 창의 닫기 버튼을 눌러도 조사 중인 두 소지품 창을 함께 닫습니다.
            if (Instance == this && ValleyCorpseWindow.IsOpen) { ValleyCorpseWindow.Instance.Close(); return; }
            SetOpen(false);
        }
        public void SetOpen(bool value)
        {
            if (opened == value || (value && ((health && health.Dead) || BossCinematicUI.Hidden || StoryBook.BlocksInput || SeasonLoadingScreen.IsLoading))) return;
            if (value)
            {
                // 시간과 이동 상태는 유지하고, 마우스만 아이템 조작에 사용합니다.
                cursorMode = Cursor.lockState; cursorVisible = Cursor.visible;
                if (weapons) { weaponInput = weapons.readInput; weapons.readInput = false; }
                if (playerCamera) { cameraInput = playerCamera.readInput; playerCamera.readInput = false; }
                Cursor.lockState = CursorLockMode.None; Cursor.visible = true;
            }
            else
            {
                EndDrag(); HideTooltip();
                if (weapons) weapons.readInput = weaponInput;
                if (playerCamera) playerCamera.readInput = cameraInput;
                Cursor.lockState = cursorMode; Cursor.visible = cursorVisible;
                if (EventSystem.current) EventSystem.current.SetSelectedGameObject(null);
            }
            opened = value; consumedFrame = Time.frameCount;
            windowRoot.SetActive(value);
            if (value) { Refresh(); nextPreview = 0; }
        }
        public Vector2Int Footprint(string id)
        {
            if (IsPotion(id)) return Vector2Int.one;
            return WeaponFootprint(WarehouseEntry(id)?.weapon ?? inventory.FindInstance(id));
        }
        internal static Vector2Int WeaponFootprint(InventoryWeapon w)
        {
            if (!w) return Vector2Int.one;
            switch (w.weaponCategory)
            {
                // 검도 활처럼 2×4칸을 사용하며 아이콘은 기존 비율로 가운데 표시합니다.
                case InventoryWeapon.WeaponCategory.Sword: return new Vector2Int(2, 4);
                case InventoryWeapon.WeaponCategory.Bow: return new Vector2Int(2, 4);
                // 거대 도끼는 넓은 날과 긴 자루에 맞춰 가방·창고·시체에서 3×5칸을 사용합니다.
                case InventoryWeapon.WeaponCategory.Axe: return new Vector2Int(3, 5);
                case InventoryWeapon.WeaponCategory.Boomerang: return new Vector2Int(2, 2);
                case InventoryWeapon.WeaponCategory.Dagger: return new Vector2Int(1, 2);
                default: return new Vector2Int(1, 3);
            }
        }
        bool Free(string id, Vector2Int at, string ignoredId = null)
        {
            return Free(Footprint(id), at, id, ignoredId);
        }
        bool Free(Vector2Int size, Vector2Int at, string id = null, string ignoredId = null)
        {
            if (at.x < 0 || at.y < 0 || at.x + size.x > columns || at.y + size.y > rows) return false;
            foreach (var other in ids)
            {
                if (other == id || other == ignoredId || !positions.TryGetValue(other, out var p)) continue;
                var s = Footprint(other);
                if (at.x < p.x + s.x && at.x + size.x > p.x && at.y < p.y + s.y && at.y + size.y > p.y) return false;
            }
            return true;
        }
        public bool MoveItem(string id, Vector2Int at)
        {
            if(SendNetwork(ValleyNetworkActor.Command.Move,id,x:at.x,y:at.y))return false;
            int equippedSlot = WeaponSlotFor(id);
            int equippedPotion = PotionSlotFor(id);
            if (!ids.Contains(id) && equippedSlot < 0 && equippedPotion < 0) return false;
            // 겹쳐 놓기로 합칠 수 있는 것은 같은 회복 물약뿐입니다.
            if (IsPotion(id))
                foreach (var stack in potionStacks)
                    if (stack.id != id && ids.Contains(stack.id) && positions.TryGetValue(stack.id, out var p) && p == at)
                        return TryMergePotions(id, stack.id);
            if (!Free(id, at)) return false;
            // 장착칸에서 가방으로 드래그하면 같은 인스턴스의 장착을 해제합니다.
            positions[id] = at;
            if (equippedSlot >= 0) inventory.ClearSlot(equippedSlot);
            if (equippedPotion >= 0) equippedPotionIds[equippedPotion] = null;
            Refresh(); return true;
        }
        int WeaponSlotFor(string id)
        {
            if (string.IsNullOrEmpty(id) || !inventory) return -1;
            for (int slot = 0; slot < weaponSlots.Length; slot++)
                if (inventory.SlotInstanceId(slot) == id) return slot;
            return -1;
        }
        bool FindBagSpace(string id, out Vector2Int at, string ignoredId = null)
        {
            for (int y = 0; y < rows; y++) for (int x = 0; x < columns; x++)
            {
                at = new Vector2Int(x, y);
                if (Free(id, at, ignoredId)) return true;
            }
            at = default; return false;
        }
        bool EquipWeapon(int slot, string id)
        {
            if(SendNetwork(ValleyNetworkActor.Command.EquipWeapon,id,x:slot))return false;
            if(slot<0||slot>=2)return false;
            string previous = inventory.SlotInstanceId(slot);
            // 교체되는 장비가 돌아갈 공간을 먼저 확인해 가방이 찼을 때 사라지지 않게 합니다.
            if (WeaponSlotFor(id) < 0 && !string.IsNullOrEmpty(previous))
            {
                if (!FindBagSpace(previous, out var at, id)) return false;
                positions[previous] = at;
            }
            return inventory.AssignSlot(slot, id);
        }
        bool UnequipWeapon(int slot)
        {
            if(SendNetwork(ValleyNetworkActor.Command.UnequipWeapon,x:slot))return false;
            string id = inventory.SlotInstanceId(slot);
            if (string.IsNullOrEmpty(id) || !FindBagSpace(id, out var at)) return false;
            positions[id] = at; inventory.ClearSlot(slot); return true;
        }
        int FirstFreeWeaponSlot()
        {
            // 우클릭 장착은 현재 선택한 무기와 무관하게 왼쪽 빈 칸부터 채웁니다.
            for (int slot = 0; slot < weaponSlots.Length; slot++)
                if (string.IsNullOrEmpty(inventory.SlotInstanceId(slot))) return slot;
            return 0;
        }
        int PotionSlotFor(string id)
        {
            return string.IsNullOrEmpty(id) ? -1 : System.Array.IndexOf(equippedPotionIds, id);
        }
        int FirstFreePotionSlot()
        {
            for (int slot = 0; slot < PotionSlotCount; slot++)
                if (string.IsNullOrEmpty(equippedPotionIds[slot])) return slot;
            return 0;
        }
        bool UnequipPotion(int slot)
        {
            if(SendNetwork(ValleyNetworkActor.Command.UnequipPotion,x:slot))return false;
            string id = PotionSlotInstanceId(slot);
            if (string.IsNullOrEmpty(id) || !FindBagSpace(id, out var at)) return false;
            positions[id] = at;
            equippedPotionIds[slot] = null;
            Refresh(); return true;
        }
        bool EquipPotion(int slot, string id, bool merge = false)
        {
            if(SendNetwork(ValleyNetworkActor.Command.EquipPotion,id,x:slot,y:merge?1:0))return false;
            var stack = FindPotionStack(id);
            if (stack == null || slot < 0 || slot >= PotionSlotCount) return false;
            int sourceSlot = PotionSlotFor(id);
            if (sourceSlot == slot) return true;
            var equipped = FindPotionStack(equippedPotionIds[slot]);
            // 직접 겹쳐 드래그할 때만 합칩니다. 우클릭은 빈 칸 우선, 가득 차면 첫 칸 교체입니다.
            if (merge && equipped != null && equipped.count < PotionStackLimit)
                return TryMergePotions(id, equipped.id);
            if (sourceSlot >= 0) equippedPotionIds[sourceSlot] = equippedPotionIds[slot];
            else if (equipped != null)
            {
                if (!FindBagSpace(equipped.id, out var at, id)) return false;
                positions[equipped.id] = at;
            }
            equippedPotionIds[slot] = id;
            Refresh(); return true;
        }
        static bool IsPotion(string id)
        {
            return id == PotionId || (id != null && id.StartsWith(PotionId + ":", System.StringComparison.Ordinal));
        }
        PotionStack FindPotionStack(string id)
        {
            if (id == PotionId) return potionStacks.Count > 0 ? potionStacks[0] : null;
            return potionStacks.Find(stack => stack.id == id);
        }
        void SyncPotionStacks()
        {
            int total = economy ? economy.HealingPotions : 0;
            long held = 0;
            foreach (var stack in potionStacks) held += stack.count;
            long difference = total - held;
            // 획득분은 빈 여유부터 채우고, 넘친 물약은 새 1칸 묶음으로 보관합니다.
            if (difference > 0)
            {
                foreach (var stack in potionStacks)
                {
                    int added = (int)System.Math.Min(difference, PotionStackLimit - stack.count);
                    stack.count += added; difference -= added;
                    if (difference == 0) break;
                }
                while (difference > 0)
                {
                    int count = (int)System.Math.Min(difference, PotionStackLimit);
                    potionStacks.Add(new PotionStack { id = PotionId + ":" + nextPotionStackId++, count = count });
                    difference -= count;
                }
            }
            else if (difference < 0)
            {
                // 다른 사용 경로에서도 총수량과 각 묶음의 합계가 일치하도록 맞춥니다.
                for (int i = potionStacks.Count - 1; i >= 0 && difference < 0; i--)
                {
                    int removed = (int)System.Math.Min(-difference, potionStacks[i].count);
                    potionStacks[i].count -= removed; difference += removed;
                }
            }
            potionStacks.RemoveAll(stack => stack.count == 0);
            for (int slot = 0; slot < PotionSlotCount; slot++)
                if (FindPotionStack(equippedPotionIds[slot]) == null) equippedPotionIds[slot] = null;
            // 시작 물약만 한 번 장착합니다. 직접 해제한 칸을 갱신 때 다시 채우지 않습니다.
            if (!potionLoadoutInitialized && potionStacks.Count > 0)
            {
                equippedPotionIds[0] = potionStacks[0].id;
                potionLoadoutInitialized = true;
            }
            displayedPotionTotal = total;
        }
        public bool TryMergePotions(string sourceId, string targetId)
        {
            if(SendNetwork(ValleyNetworkActor.Command.Merge,sourceId,targetId))return false;
            var source = FindPotionStack(sourceId);
            var target = FindPotionStack(targetId);
            if (source == null || target == null || source == target || target.count >= PotionStackLimit) return false;
            int moved = Mathf.Min(source.count, PotionStackLimit - target.count);
            target.count += moved; source.count -= moved;
            if (source.count == 0)
            {
                potionStacks.Remove(source);
                int slot = PotionSlotFor(sourceId);
                if (slot >= 0) equippedPotionIds[slot] = null;
            }
            // 부분 합치기는 남은 수량을 원래 칸에 두며, 보유 총수량은 바꾸지 않습니다.
            Refresh(); return true;
        }
        public void Refresh()
        {
            if (!inventory || cards == null) return;
            SyncPotionStacks();
            ids.Clear();
            foreach (var stack in potionStacks) if (PotionSlotFor(stack.id) < 0) ids.Add(stack.id);
            // 같은 무기 데이터라도 서로 다른 인스턴스 ID이므로 묶이지 않습니다.
            for (int i = 0; i < inventory.OwnedWeapons.Count; i++)
                if (inventory.OwnedWeapons[i])
                {
                    string id = inventory.GetInstanceId(i);
                    // 소유 데이터는 유지하되 장착한 장비는 가방 칸을 차지하지 않습니다.
                    if (WeaponSlotFor(id) < 0) ids.Add(id);
                }
            foreach (var id in new List<string>(positions.Keys)) if (!ids.Contains(id)) positions.Remove(id);
            for (int i = 0; i < ids.Count; i++)
            {
                var id = ids[i];
                if (positions.ContainsKey(id)) continue;
                // 처음에는 시안처럼 물약, 검, 활 사이에 여백을 둡니다.
                var preferred = IsPotion(id) ? Vector2Int.zero : new Vector2Int(i == potionStacks.Count ? 2 : 5, 0);
                if (Free(id, preferred)) positions[id] = preferred;
                else
                {
                    bool found = false;
                    for (int y = 0; y < rows && !found; y++) for (int x = 0; x < columns; x++)
                        if (Free(id, new Vector2Int(x, y))) { positions[id] = new Vector2Int(x, y); found = true; break; }
                }
            }
            int used = 0;
            for (int i = 0; i < cards.Length; i++)
            {
                var card = cards[i];
                bool show = i < ids.Count && positions.ContainsKey(ids[i]);
                card.gameObject.SetActive(show); if (!show) continue;
                var id = ids[i]; var p = positions[id]; var size = Footprint(id);
                var rect = (RectTransform)card.transform;
                rect.anchoredPosition = new Vector2(p.x * cellSize.x, -p.y * cellSize.y);
                rect.sizeDelta = Vector2.Scale(size, cellSize);
                card.Bind(id); used += size.x * size.y;
            }
            for (int i = 0; i < weaponSlots.Length; i++) weaponSlots[i].Bind(inventory.SlotInstanceId(i));
            if (potionSlots != null)
                for (int slot = 0; slot < potionSlots.Length; slot++)
                    if (potionSlots[slot]) potionSlots[slot].Bind(PotionSlotInstanceId(slot));
            RefreshHealth();
            if (damageText) damageText.text = inventory.EquippedWeapon ? inventory.EquippedWeapon.DamageLabel : "—";
            if (speedText && motor) speedText.text = motor.moveSpeed.ToString("0.#");
            if (capacityText) capacityText.text = used + " / " + columns * rows;
            if (lobbyMode) RefreshWarehouse();
        }
        void RefreshHealth()
        {
            // 창을 연 채 피격·회복되어도 체력 표시는 따라가며 아이템 배치는 재생성하지 않습니다.
            if (!healthText || !health || (displayedHealth == health.Current && displayedMaxHealth == health.maxHealth)) return;
            displayedHealth = health.Current; displayedMaxHealth = health.maxHealth;
            healthText.text = displayedHealth.ToString("0.#") + " / " + displayedMaxHealth.ToString("0.#");
        }
        public void PaintIcon(RawImage icon, string id, Vector2 available)
        {
            bool potion = IsPotion(id);
            var item = potion ? null : WarehouseEntry(id)?.weapon ?? inventory.FindInstance(id);
            PaintItemIcon(icon, item, potion, itemAtlas, available, axeIcon);
        }
        // 일반 가방과 시체 가방이 같은 아틀라스 크롭·비율을 사용합니다.
        public static void PaintItemIcon(RawImage icon, InventoryWeapon item, bool potion, Texture2D itemAtlas, Vector2 available, Sprite axeIcon = null)
        {
            if (!icon) return;
            icon.enabled = potion || item;
            if (!icon.enabled) return;
            Rect crop; float aspect;
            if (potion || item.weaponCategory == InventoryWeapon.WeaponCategory.Sword || item.weaponCategory == InventoryWeapon.WeaponCategory.Bow)
            {
                // 원본 아틀라스의 투명 여백을 제외해 칸 안에서 실제 무기 비율을 보존합니다.
                crop = potion ? new Rect(184f/2172, 124f/724, 356f/2172, 476f/724)
                    : item.weaponCategory == InventoryWeapon.WeaponCategory.Sword ? new Rect(950f/2172, 30f/724, 222f/2172, 694f/724)
                    : new Rect(1618f/2172, 38f/724, 376f/2172, 658f/724);
                icon.texture = itemAtlas; aspect = crop.width * 2172 / (crop.height * 724);
            }
            else
            {
                var sprite = item.weaponCategory == InventoryWeapon.WeaponCategory.Axe && axeIcon ? axeIcon : item.icon;
                if (!sprite) { icon.enabled = false; return; }
                icon.texture = sprite.texture; var r = sprite.rect;
                crop = new Rect(r.x / sprite.texture.width, r.y / sprite.texture.height, r.width / sprite.texture.width, r.height / sprite.texture.height);
                aspect = r.width / r.height;
            }
            icon.uvRect = crop;
            float h = Mathf.Min(available.y, available.x / Mathf.Max(.01f, aspect));
            icon.rectTransform.sizeDelta = new Vector2(h * aspect, h);
        }
        public string Badge(string id)
        {
            var stored = WarehouseEntry(id);
            if (stored != null) return stored.potions > 0 ? stored.potions.ToString() : "";
            var stack = FindPotionStack(id);
            return stack != null ? stack.count.ToString() : "";
        }
        public void Click(ValleyInventoryItem card, PointerEventData e)
        {
            if (e.dragging || string.IsNullOrEmpty(card.ItemId)) return;
            if (lobbyMode && card.warehouseItem)
            {
                if (e.button == PointerEventData.InputButton.Right) { TakeWarehouseItem(card.ItemId, null); SaveLobbyItems(); }
                return;
            }
            if (IsPotion(card.ItemId))
            {
                // 물약 우클릭도 장비처럼 장착/해제만 하며 회복으로 소모하지 않습니다.
                if (e.button == PointerEventData.InputButton.Right)
                {
                    int slot = PotionSlotFor(card.ItemId);
                    if (slot >= 0) UnequipPotion(slot);
                    else EquipPotion(FirstFreePotionSlot(), card.ItemId);
                }
                if (lobbyMode) SaveLobbyItems();
                return;
            }
            if (card.equipmentSlot >= 0)
            {
                if (e.button == PointerEventData.InputButton.Right) UnequipWeapon(card.equipmentSlot);
                else inventory.SelectSlot(card.equipmentSlot);
            }
            else if (e.button == PointerEventData.InputButton.Right || e.clickCount == 2)
                EquipWeapon(FirstFreeWeaponSlot(), card.ItemId);
            Refresh();
            if (lobbyMode) SaveLobbyItems();
        }
        public void UsePotion()
        {
            SyncPotionStacks();
            // 기존 사용 키는 위에서부터 첫 번째로 남아 있는 장착 묶음을 사용합니다.
            foreach (string id in equippedPotionIds)
                if (!string.IsNullOrEmpty(id)) { UsePotionStack(id); return; }
        }
        void UsePotionStack(string id)
        {
            if (!economy) return;
            SyncPotionStacks();
            var stack = FindPotionStack(id);
            if (stack == null) return;
            string message;
            // 사용 키로 회복에 성공했을 때만 장착 묶음을 줄이고 기존 쿨타임을 따릅니다.
            if (economy.TryUseHealingPotion(out message))
            {
                stack.count--;
                if (stack.count == 0) potionStacks.Remove(stack);
            }
            Refresh();
        }
        public bool CanUsePotionSlot(int slot, string expectedId, float duration, out string message)
        {
            SyncPotionStacks();
            message = "선택한 칸에 물약이 없습니다.";
            if (string.IsNullOrEmpty(expectedId) || PotionSlotInstanceId(slot) != expectedId
                || PotionCountInSlot(slot) <= 0 || !economy) return false;
            return economy.CanUseHealingPotion(out message, recoveryDuration: duration);
        }
        public bool TryUsePotionSlot(int slot, string expectedId, float duration, out string message)
        {
            // 마시는 순간에도 같은 칸·같은 묶음인지 확인해 다른 칸의 물약이 소모되지 않게 합니다.
            if (!CanUsePotionSlot(slot, expectedId, duration, out message)) return false;
            var stack = FindPotionStack(expectedId);
            if (!economy.TryUseHealingPotion(out message, recoveryDuration: duration)) return false;
            stack.count--;
            if (stack.count == 0) potionStacks.Remove(stack);
            Refresh(); return true;
        }
        public void BeginDrag(ValleyInventoryItem card, PointerEventData e)
        {
            if (!opened || string.IsNullOrEmpty(card.ItemId) || e.button != PointerEventData.InputButton.Left) return;
            dragged = card; draggingId = card.ItemId; HideTooltip();
            var size = Vector2.Scale(Footprint(draggingId), cellSize);
            dragGhost.sizeDelta = size;
            PaintIcon(dragIcon, draggingId, size - Vector2.one * 8);
            dragGhost.gameObject.SetActive(true); MoveDrag(e);
        }
        public void MoveDrag(PointerEventData e)
        {
            if (!dragged && !draggingCorpseItem) return;
            // 로비는 축소되는 레이아웃 좌표를, 인게임은 기존 Canvas 좌표를 사용합니다.
            var dragSpace = lobbyMode ? (RectTransform)dragGhost.parent : (RectTransform)canvas.transform;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(dragSpace, e.position, null, out var p);
            dragGhost.anchoredPosition = p;
            if (lobbyMode) UpdateLobbyPlacement(e.position);
        }
        public void Drop(PointerEventData e)
        {
            if (!dragged) return;
            if (lobbyMode) { DropLobbyItem(e.position); EndDrag(); SaveLobbyItems(); return; }
            string id = draggingId;
            foreach (var slot in weaponSlots)
                if (!IsPotion(id) && RectTransformUtility.RectangleContainsScreenPoint((RectTransform)slot.transform, e.position, null))
                { EquipWeapon(slot.equipmentSlot, id); EndDrag(); Refresh(); return; }
            if (IsPotion(id) && potionSlots != null)
                for (int slot = 0; slot < potionSlots.Length; slot++)
                    if (potionSlots[slot] && RectTransformUtility.RectangleContainsScreenPoint((RectTransform)potionSlots[slot].transform, e.position, null))
                    { EquipPotion(slot, id, true); EndDrag(); Refresh(); return; }
            RectTransformUtility.ScreenPointToLocalPointInRectangle(grid, e.position, null, out var p);
            var size = Footprint(id);
            var cell = new Vector2Int(Mathf.FloorToInt(p.x / cellSize.x - (size.x - 1) * .5f), Mathf.FloorToInt(-p.y / cellSize.y - (size.y - 1) * .5f));
            // 물약끼리만 최대 3개까지 합치고, 무기나 경계와 겹치면 원래 자리로 돌아갑니다.
            if (RectTransformUtility.RectangleContainsScreenPoint(grid, e.position, null)) MoveItem(id, cell);
            else if (OutsideInventory(e.position)) DropWorldItem(id);
            EndDrag();
        }
        public void EndDrag() { dragged = null; draggingId = null; draggingCorpseItem = false; if (dragGhost) dragGhost.gameObject.SetActive(false); if (lobbyPlacement) lobbyPlacement.gameObject.SetActive(false); }
        public void ShowTooltip(string id)
        {
            if (!tooltip || !tooltipGroup || dragged || string.IsNullOrEmpty(id)) return;
            var w = inventory.FindInstance(id);
            var stack = FindPotionStack(id);
            tooltip.text = IsPotion(id) ? "회복 물약  ·  체력 1 회복  ·  " + (stack != null ? stack.count : 0) + "/3개"
                : w ? w.displayName + "  ·  공격력 " + w.DamageLabel : "";
            tooltipGroup.alpha = string.IsNullOrEmpty(tooltip.text) ? 0 : 1;
        }
        public void HideTooltip() { if (tooltipGroup) tooltipGroup.alpha = 0; }
        void OnDisable()
        {
            if (soloLoadoutInitialized) ValleyLoadoutSession.Commit();
            if (lobbyMode) CloseLobbyItems(); else if (opened) Close();
        }
        void OnDestroy() { if (inventory) inventory.Changed -= Refresh; if (Instance == this) Instance = null; }
    }
}
