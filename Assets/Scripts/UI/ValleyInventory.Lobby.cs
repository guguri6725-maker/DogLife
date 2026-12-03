using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace DogLife
{
    public sealed partial class ValleyInventory
    {
        [Header("로비 소지품 / 창고 — Hierarchy 참조")]
        public bool lobbyMode;
        public RectTransform warehouseGrid;
        public ValleyInventoryItem[] warehouseCards;
        public Image lobbyPlacement;
        public int warehouseColumns = 12, warehouseRows = 12;
        public Vector2 warehouseCellSize = new Vector2(50, 50);
        readonly List<SoloPlayerCorpse.BagEntry> warehouse = new List<SoloPlayerCorpse.BagEntry>();
        string lobbyKey, starterBag;
        InventoryWeapon[] lobbyCatalog;

        [Serializable] sealed class StoredItem
        {
            public string id, weapon;
            public int count, x, y;
        }
        [Serializable] sealed class LobbyItems
        {
            public string bag;
            public List<StoredItem> warehouse = new List<StoredItem>();
        }

        // 출전/복귀에서는 가방 부분만 교체해 캐릭터별 창고를 보존합니다.
        public static string ReadSavedLobbyBag(string characterId)
        {
            if (string.IsNullOrEmpty(characterId)) return null;
            string json = PlayerPrefs.GetString("SpringValley.LobbyInventory.v1." + characterId, "");
            return string.IsNullOrEmpty(json) ? null : JsonUtility.FromJson<LobbyItems>(json)?.bag;
        }
        public static void WriteSavedLobbyBag(string characterId, string bagJson)
        {
            if (string.IsNullOrEmpty(characterId) || string.IsNullOrEmpty(bagJson)) return;
            string key = "SpringValley.LobbyInventory.v1." + characterId;
            string json = PlayerPrefs.GetString(key, "");
            var saved = string.IsNullOrEmpty(json) ? new LobbyItems() : JsonUtility.FromJson<LobbyItems>(json);
            if (saved == null) saved = new LobbyItems();
            saved.bag = bagJson;
            PlayerPrefs.SetString(key, JsonUtility.ToJson(saved));
            PlayerPrefs.Save();
        }

        // 기존 인게임 가방 로직을 사용하되 로비의 저장은 SpringValley 캐릭터별로 분리합니다.
        public void OpenLobbyItems(ValleyCharacterProfile profile)
        {
            if (!lobbyMode) return;
            EndDrag();
            if (profile == null)
            {
                CloseLobbyItems();
                foreach (var card in cards) card.gameObject.SetActive(false);
                foreach (var card in warehouseCards) card.gameObject.SetActive(false);
                foreach (var slot in weaponSlots) slot.Bind(null);
                foreach (var slot in potionSlots) slot.Bind(null);
                return;
            }
            profile.EnsureInventoryId();
            if (starterBag == null)
            {
                starterBag = CaptureNetworkSnapshot();
                var available = new List<InventoryWeapon>(inventory.OwnedWeapons);
                var catalog = Resources.Load<RunWeaponCatalog>("RunWeaponCatalog");
                if (catalog) available.AddRange(catalog.weapons);
                lobbyCatalog = available.ToArray();
            }
            string key = "SpringValley.LobbyInventory.v1." + profile.inventoryId;
            if (lobbyKey != key)
            {
                SaveLobbyItems();
                lobbyKey = key;
                warehouse.Clear();
                var saved = PlayerPrefs.HasKey(key) ? JsonUtility.FromJson<LobbyItems>(PlayerPrefs.GetString(key)) : null;
                ApplyNetworkSnapshot(saved != null && !string.IsNullOrEmpty(saved.bag) ? saved.bag : starterBag);
                if (saved != null && saved.warehouse != null)
                    foreach (var item in saved.warehouse)
                    {
                        var weapon = Array.Find(lobbyCatalog, w => w && w.name == item.weapon);
                        if (!weapon && item.count <= 0) continue;
                        warehouse.Add(new SoloPlayerCorpse.BagEntry { instanceId = item.id, weapon = weapon,
                            potions = Mathf.Clamp(item.count, 0, PotionStackLimit),
                            size = weapon ? WeaponFootprint(weapon) : Vector2Int.one,
                            position = new Vector2Int(item.x, item.y) });
                    }
            }
            opened = true;
            Refresh();
        }
        public void CloseLobbyItems()
        {
            if (!lobbyMode) return;
            EndDrag(); SaveLobbyItems(); opened = false;
        }
        public void SaveLobbyItems()
        {
            if (!lobbyMode || string.IsNullOrEmpty(lobbyKey) || !Application.isPlaying) return;
            var saved = new LobbyItems { bag = CaptureNetworkSnapshot() };
            foreach (var item in warehouse)
                saved.warehouse.Add(new StoredItem { id = item.instanceId, weapon = item.weapon ? item.weapon.name : "",
                    count = item.potions, x = item.position.x, y = item.position.y });
            PlayerPrefs.SetString(lobbyKey, JsonUtility.ToJson(saved));
            PlayerPrefs.Save();
        }
        SoloPlayerCorpse.BagEntry WarehouseEntry(string id)
        {
            return lobbyMode && !string.IsNullOrEmpty(id) ? warehouse.Find(item => item.instanceId == id) : null;
        }
        void RefreshWarehouse()
        {
            if (warehouseCards == null) return;
            for (int i = 0; i < warehouseCards.Length; i++)
            {
                var card = warehouseCards[i];
                card.gameObject.SetActive(i < warehouse.Count);
                if (i >= warehouse.Count) continue;
                var item = warehouse[i];
                var rect = (RectTransform)card.transform;
                rect.anchoredPosition = new Vector2(item.position.x * warehouseCellSize.x, -item.position.y * warehouseCellSize.y);
                rect.sizeDelta = Vector2.Scale(item.size, warehouseCellSize);
                card.Bind(item.instanceId);
            }
        }
        bool WarehouseFree(Vector2Int size, Vector2Int at, string ignored = null)
        {
            if (at.x < 0 || at.y < 0 || at.x + size.x > warehouseColumns || at.y + size.y > warehouseRows) return false;
            foreach (var item in warehouse)
            {
                if (item.instanceId == ignored) continue;
                var p = item.position; var s = item.size;
                if (at.x < p.x + s.x && at.x + size.x > p.x && at.y < p.y + s.y && at.y + size.y > p.y) return false;
            }
            return true;
        }
        public bool MoveToWarehouse(string id, Vector2Int at)
        {
            if (!lobbyMode || !opened) return false;
            var stored = WarehouseEntry(id);
            var stack = FindPotionStack(id);
            var weapon = stored != null ? stored.weapon : inventory.FindInstance(id);
            int count = stored != null ? stored.potions : stack != null ? stack.count : 0;
            if (!weapon && count <= 0) return false;
            // 같은 칸의 물약은 3개까지 합치고 남은 수량은 원래 위치에 남깁니다.
            var target = warehouse.Find(item => item.instanceId != id && item.position == at);
            if (count > 0 && target != null && target.potions > 0 && target.potions < PotionStackLimit)
            {
                int moved = Mathf.Min(count, PotionStackLimit - target.potions);
                target.potions += moved;
                if (stored != null) { stored.potions -= moved; if (stored.potions == 0) warehouse.Remove(stored); }
                else RemoveCorpseItem(new SoloPlayerCorpse.BagEntry { instanceId = id, potions = count }, moved);
                Refresh(); return true;
            }
            var size = weapon ? WeaponFootprint(weapon) : Vector2Int.one;
            if (!WarehouseFree(size, at, id)) return false;
            if (stored != null) stored.position = at;
            else
            {
                var entry = new SoloPlayerCorpse.BagEntry { instanceId = id, weapon = weapon, potions = count, size = size, position = at };
                warehouse.Add(entry);
                RemoveCorpseItem(entry, count);
            }
            Refresh(); return true;
        }
        public bool TakeWarehouseItem(string id, Vector2Int? at)
        {
            if (!lobbyMode || !opened) return false;
            var item = WarehouseEntry(id);
            if (item == null) return false;
            int taken = ReceiveCorpseItem(item, at);
            if (taken <= 0) return false;
            if (item.weapon || taken >= item.potions) warehouse.Remove(item);
            else item.potions -= taken;
            Refresh(); return true;
        }
        public bool EquipWarehouseItem(string id, int slot)
        {
            if (!lobbyMode || !opened) return false;
            var item = WarehouseEntry(id);
            if (item == null) return false;
            if (item.weapon)
            {
                if (slot < 0 || slot >= weaponSlots.Length) return false;
                string previous = inventory.SlotInstanceId(slot);
                Vector2Int at;
                if (!string.IsNullOrEmpty(previous) && !FindBagSpace(previous, out at)) return false;
                if (!inventory.RestoreWorldWeapon(item.weapon, id)) return false;
                if (!EquipWeapon(slot, id)) { inventory.RemoveInstance(id); return false; }
                warehouse.Remove(item);
            }
            else
            {
                if (slot < 0 || slot >= PotionSlotCount) return false;
                var previous = FindPotionStack(equippedPotionIds[slot]);
                // 직접 장착칸에 겹치면 먼저 중첩하고, 꽉 찬 묶음 교체는 가방 공간을 확인합니다.
                if (previous != null && previous.count < PotionStackLimit)
                {
                    int moved = Mathf.Min(item.potions, PotionStackLimit - previous.count);
                    previous.count += moved; item.potions -= moved;
                    economy.SetHealingPotions(economy.HealingPotions + moved);
                    if (item.potions == 0) warehouse.Remove(item);
                }
                else
                {
                    if (previous != null)
                    {
                        if (!FindBagSpace(previous.id, out var at)) return false;
                        positions[previous.id] = at;
                    }
                    string newId = PotionId + ":" + nextPotionStackId++;
                    potionStacks.Add(new PotionStack { id = newId, count = item.potions });
                    equippedPotionIds[slot] = newId; potionLoadoutInitialized = true;
                    economy.SetHealingPotions(economy.HealingPotions + item.potions);
                    warehouse.Remove(item);
                }
            }
            Refresh(); return true;
        }
        bool LobbyCell(RectTransform area, Vector2 cellSize, Vector2 screen, string id, out Vector2Int cell)
        {
            cell = default;
            if (!area || !RectTransformUtility.RectangleContainsScreenPoint(area, screen, null)) return false;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(area, screen, null, out var p);
            var size = Footprint(id);
            cell = new Vector2Int(Mathf.FloorToInt((p.x - area.rect.xMin) / cellSize.x - (size.x - 1) * .5f),
                Mathf.FloorToInt((area.rect.yMax - p.y) / cellSize.y - (size.y - 1) * .5f));
            return true;
        }
        void DropLobbyItem(Vector2 screen)
        {
            string id = draggingId;
            bool stored = WarehouseEntry(id) != null;
            var slots = IsPotion(id) ? potionSlots : weaponSlots;
            for (int i = 0; i < slots.Length; i++)
                if (RectTransformUtility.RectangleContainsScreenPoint((RectTransform)slots[i].transform, screen, null))
                {
                    if (stored) EquipWarehouseItem(id, i);
                    else if (IsPotion(id)) EquipPotion(i, id, true);
                    else EquipWeapon(i, id);
                    Refresh(); return;
                }
            if (LobbyCell(warehouseGrid, warehouseCellSize, screen, id, out var storageCell)) MoveToWarehouse(id, storageCell);
            else if (LobbyCell(grid, cellSize, screen, id, out var bagCell))
            {
                if (stored) TakeWarehouseItem(id, bagCell);
                else MoveItem(id, bagCell);
            }
            // 로비의 창 밖으로 놓으면 취소합니다. 실수로 아이템을 버리거나 복제하지 않습니다.
        }
        void UpdateLobbyPlacement(Vector2 screen)
        {
            if (!lobbyPlacement) return;
            bool storage = LobbyCell(warehouseGrid, warehouseCellSize, screen, draggingId, out var at);
            if (!storage && !LobbyCell(grid, cellSize, screen, draggingId, out at))
            { lobbyPlacement.gameObject.SetActive(false); return; }
            var area = storage ? warehouseGrid : grid;
            var cells = storage ? warehouseCellSize : cellSize;
            var size = Footprint(draggingId);
            bool free = storage ? WarehouseFree(size, at, draggingId) : Free(draggingId, at);
            if (IsPotion(draggingId))
            {
                if (storage) free |= warehouse.Exists(item => item.instanceId != draggingId && item.position == at && item.potions > 0 && item.potions < PotionStackLimit);
                else free |= potionStacks.Exists(item => item.id != draggingId && item.count < PotionStackLimit && ids.Contains(item.id) && positions.TryGetValue(item.id, out var p) && p == at);
            }
            // 셀 미리보기는 이미 만들어 둔 Image 하나의 위치와 색만 바꿉니다.
            var rect = lobbyPlacement.rectTransform;
            rect.SetParent(area, false); rect.SetAsLastSibling();
            rect.anchoredPosition = new Vector2(at.x * cells.x, -at.y * cells.y);
            rect.sizeDelta = Vector2.Scale(size, cells);
            lobbyPlacement.color = free ? new Color(.75f, .65f, .32f, .24f) : new Color(.85f, .18f, .12f, .28f);
            lobbyPlacement.gameObject.SetActive(true);
            dragGhost.sizeDelta = Vector2.Scale(size, cells);
            PaintIcon(dragIcon, draggingId, dragGhost.sizeDelta - Vector2.one * 8);
        }
    }
}
