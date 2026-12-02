using System;
using System.Collections.Generic;
using UnityEngine;

namespace DogLife
{
    public sealed partial class ValleyInventory
    {
        [Serializable] public sealed class NetworkBag
        {
            public string[] weapons, ids, slots, potions, potionSlots, placed;
            public int[] counts, xs, ys;
            public int active, next, total;
        }
        InventoryWeapon[] networkCatalog;
        public void BecomeLocalInventory() { Instance = this; }
        bool SendNetwork(ValleyNetworkActor.Command command, string id = "", string second = "", int x = 0, int y = 0)
        { var actor = ValleyNetworkRules.Actor(this); return actor && actor.Request(command, id, second, x, y); }
        public void ApplyNetworkCommand(ValleyNetworkActor.Command command, string id, string second, int x, int y)
        {
            if (!ValleyNetworkRules.Server || health.Dead) return;
            switch (command)
            {
                case ValleyNetworkActor.Command.Move: MoveItem(id, new Vector2Int(x, y)); break;
                case ValleyNetworkActor.Command.EquipWeapon: EquipWeapon(x, id); break;
                case ValleyNetworkActor.Command.UnequipWeapon: if (x >= 0 && x < 2) UnequipWeapon(x); break;
                case ValleyNetworkActor.Command.EquipPotion: EquipPotion(x, id, y != 0); break;
                case ValleyNetworkActor.Command.UnequipPotion: if (x >= 0 && x < 3) UnequipPotion(x); break;
                case ValleyNetworkActor.Command.Merge: TryMergePotions(id, second); break;
                case ValleyNetworkActor.Command.Drop: DropWorldItem(id); break;
            }
        }
        public string CaptureNetworkSnapshot()
        {
            Refresh();
            var data = new NetworkBag { weapons = new string[inventory.OwnedWeapons.Count], ids = new string[inventory.OwnedWeapons.Count],
                slots = new[] { inventory.SlotInstanceId(0), inventory.SlotInstanceId(1) }, active = inventory.ActiveSlot,
                potions = new string[potionStacks.Count], counts = new int[potionStacks.Count], potionSlots = (string[])equippedPotionIds.Clone(),
                next = nextPotionStackId, total = economy.HealingPotions, placed = new string[positions.Count], xs = new int[positions.Count], ys = new int[positions.Count] };
            for (int i = 0; i < data.weapons.Length; i++) { data.weapons[i] = inventory.OwnedWeapons[i].name; data.ids[i] = inventory.GetInstanceId(i); }
            for (int i = 0; i < potionStacks.Count; i++) { data.potions[i] = potionStacks[i].id; data.counts[i] = potionStacks[i].count; }
            int index = 0; foreach (var pair in positions) { data.placed[index] = pair.Key; data.xs[index] = pair.Value.x; data.ys[index++] = pair.Value.y; }
            return JsonUtility.ToJson(data);
        }
        public void ApplyNetworkSnapshot(string json)
        {
            if (networkCatalog == null)
            {
                var available = new List<InventoryWeapon>(inventory.OwnedWeapons);
                var catalog = Resources.Load<RunWeaponCatalog>("RunWeaponCatalog");
                if (catalog) available.AddRange(catalog.weapons);
                networkCatalog = available.ToArray();
            }
            var data = JsonUtility.FromJson<NetworkBag>(json); if (data == null) return;
            // 묶음·장착·가방 좌표를 한 번에 적용해 중간 상태에서 물약이 합쳐지는 것을 막습니다.
            inventory.ApplyNetworkInventory(data, networkCatalog);
            economy.SetHealingPotions(data.total); potionStacks.Clear();
            for (int i = 0; i < data.potions.Length; i++) potionStacks.Add(new PotionStack { id = data.potions[i], count = data.counts[i] });
            Array.Copy(data.potionSlots, equippedPotionIds, PotionSlotCount);
            nextPotionStackId = data.next; potionLoadoutInitialized = true;
            positions.Clear(); for (int i = 0; i < data.placed.Length; i++) positions[data.placed[i]] = new Vector2Int(data.xs[i], data.ys[i]);
            Refresh();
        }
    }
}
