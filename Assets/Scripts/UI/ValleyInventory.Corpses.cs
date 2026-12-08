using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;

namespace DogLife
{
    public sealed partial class ValleyInventory
    {
        public RectTransform possessionsPanel, corpseInventoryAnchor;
        public GameObject characterPanel;
        Vector2 normalPossessionsPosition;
        bool inspectionLayout, characterWasVisible;
        bool draggingCorpseItem;

        // 조사 중에는 Hierarchy에 지정한 왼쪽 위치로 내 소지품을 옮기고 캐릭터 정보는 접습니다.
        public void SetInspectionLayout(bool value)
        {
            if (inspectionLayout == value || !possessionsPanel || !corpseInventoryAnchor) return;
            inspectionLayout = value;
            if (value)
            {
                normalPossessionsPosition = possessionsPanel.anchoredPosition;
                characterWasVisible = characterPanel && characterPanel.activeSelf;
                if (characterPanel) characterPanel.SetActive(false);
                possessionsPanel.anchoredPosition = corpseInventoryAnchor.anchoredPosition;
            }
            else
            {
                possessionsPanel.anchoredPosition = normalPossessionsPosition;
                if (characterPanel) characterPanel.SetActive(characterWasVisible);
            }
        }
        public SoloPlayerCorpse.BagEntry[] CaptureCorpseEquipment()
        {
            Refresh();
            var equipment = new SoloPlayerCorpse.BagEntry[5];
            for (int i = 0; i < 2; i++)
            {
                var id = inventory.SlotInstanceId(i);
                var weapon = inventory.FindInstance(id);
                equipment[i] = new SoloPlayerCorpse.BagEntry { instanceId = id, weapon = weapon, size = WeaponFootprint(weapon) };
            }
            for (int i = 0; i < 3; i++)
                equipment[i + 2] = new SoloPlayerCorpse.BagEntry { instanceId = PotionSlotInstanceId(i), potions = PotionCountInSlot(i) };
            return equipment;
        }
        // 사망 순간 가방에 있던 것만 복사합니다. 장착 무기와 물약 슬롯은 제외합니다.
        public SoloPlayerCorpse.BagEntry[] CaptureCorpseBag()
        {
            Refresh();
            var contents = new List<SoloPlayerCorpse.BagEntry>();
            foreach (string id in ids)
                if (positions.TryGetValue(id, out var at))
                    contents.Add(new SoloPlayerCorpse.BagEntry {
                        instanceId = id, weapon = inventory.FindInstance(id), potions = FindPotionStack(id)?.count ?? 0,
                        position = at, size = Footprint(id)
                    });
            return contents.ToArray();
        }

        // 시체의 장착 상태는 사망 때 유지하고, 실제로 가져간 항목만 원 소유자에게서 제거합니다.
        public void RemoveCorpseItem(SoloPlayerCorpse.BagEntry entry, int count)
        {
            if (entry.weapon) { inventory.RemoveInstance(entry.instanceId); return; }
            var stack = FindPotionStack(entry.instanceId);
            if (stack == null || !economy) return;
            int removed = Mathf.Min(stack.count, count);
            stack.count -= removed;
            if (stack.count == 0) potionStacks.Remove(stack);
            economy.SetHealingPotions(Mathf.Max(0, economy.HealingPotions - removed));
            Refresh();
        }

        // 지정 위치가 없으면 위쪽 빈칸부터 찾습니다. 공간 확인 전에는 소유권을 바꾸지 않습니다.
        public int ReceiveCorpseItem(SoloPlayerCorpse.BagEntry entry, Vector2Int? placement)
        {
            if ((ValleyNetworkRules.Active && !ValleyNetworkRules.Server) || entry == null || !entry.HasItem || !inventory || !health || health.Dead) return 0;
            Refresh();
            if (entry.weapon)
            {
                if (string.IsNullOrEmpty(entry.instanceId) || ids.Count >= cards.Length) return 0;
                var size = WeaponFootprint(entry.weapon);
                Vector2Int at;
                if (placement.HasValue) { at = placement.Value; if (!Free(size, at)) return 0; }
                else if (!FindCorpseBagSpace(size, out at)) return 0;
                // Separate players may start with the same serialized starter weapon ID.
                string id = inventory.FindInstance(entry.instanceId) ? System.Guid.NewGuid().ToString("N") : entry.instanceId;
                positions[id] = at;
                if (inventory.RestoreWorldWeapon(entry.weapon, id)) return 1;
                positions.Remove(id); return 0;
            }
            if (!economy) return 0;
            int remaining = Mathf.Min(entry.potions, PotionStackLimit, int.MaxValue - economy.HealingPotions);
            int taken = 0;
            // 자동 가져오기도 가방 안의 물약에만 합칩니다. 장착 칸을 자동으로 채우지 않습니다.
            foreach (var stack in potionStacks)
            {
                if (!ids.Contains(stack.id) || !positions.TryGetValue(stack.id, out var p)
                    || (placement.HasValue && p != placement.Value)) continue;
                int add = Mathf.Min(remaining, PotionStackLimit - stack.count);
                stack.count += add; remaining -= add; taken += add;
                if (remaining == 0) break;
            }
            if (remaining > 0 && ids.Count < cards.Length)
            {
                Vector2Int at;
                bool free = placement.HasValue ? Free(Vector2Int.one, at = placement.Value) : FindCorpseBagSpace(Vector2Int.one, out at);
                if (free)
                {
                    string id = PotionId + ":" + nextPotionStackId++;
                    potionStacks.Add(new PotionStack { id = id, count = remaining });
                    positions[id] = at; taken += remaining;
                }
            }
            if (taken > 0)
            {
                potionLoadoutInitialized = true;
                economy.SetHealingPotions(economy.HealingPotions + taken);
                Refresh();
            }
            return taken;
        }
        bool FindCorpseBagSpace(Vector2Int size, out Vector2Int at)
        {
            for (int y = 0; y < rows; y++) for (int x = 0; x < columns; x++)
            {
                at = new Vector2Int(x, y);
                if (Free(size, at)) return true;
            }
            at = default; return false;
        }
        public bool CorpseDropCell(Vector2 screen, SoloPlayerCorpse.BagEntry entry, out Vector2Int cell)
        {
            cell = default;
            if (!grid || !RectTransformUtility.RectangleContainsScreenPoint(grid, screen, null)) return false;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(grid, screen, null, out var p);
            var size = entry.weapon ? WeaponFootprint(entry.weapon) : Vector2Int.one;
            cell = new Vector2Int(Mathf.FloorToInt(p.x / cellSize.x - (size.x - 1) * .5f),
                Mathf.FloorToInt(-p.y / cellSize.y - (size.y - 1) * .5f));
            return true;
        }
        public void BeginCorpseDrag(SoloPlayerCorpse.BagEntry entry, PointerEventData e)
        {
            EndDrag(); HideTooltip(); draggingCorpseItem = true;
            var size = Vector2.Scale(entry.weapon ? WeaponFootprint(entry.weapon) : Vector2Int.one, cellSize);
            dragGhost.sizeDelta = size;
            PaintItemIcon(dragIcon, entry.weapon, entry.potions > 0, itemAtlas, size - Vector2.one * 8, axeIcon);
            dragGhost.gameObject.SetActive(true); MoveDrag(e);
        }
        public void ShowCorpseTooltip(SoloPlayerCorpse.BagEntry entry)
        {
            if (!tooltip || !tooltipGroup || draggingCorpseItem || entry == null || !entry.HasItem) return;
            tooltip.text = entry.weapon ? entry.weapon.displayName + "  ·  공격력 " + entry.weapon.DamageLabel
                : "회복 물약  ·  " + entry.potions + "/3개";
            tooltipGroup.alpha = 1;
        }
    }
}
