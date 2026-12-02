using UnityEngine;

namespace DogLife
{
    public sealed partial class ValleyInventory
    {
        public bool TryReceiveWorldItem(ValleyWorldItem item)
        {
            var net = ValleyNetworkRules.Actor(this); var drop=item?item.GetComponent<ValleyNetworkDrop>():null;
            if(net && net.Ready)
            {
                if(!drop || !drop.IsOwner(net))return false;
                if(net.Request(ValleyNetworkActor.Command.Pickup,x:(int)drop.Object.Id.Raw))return false;
                if(!drop.CanRecover(net))return false;
            }
            if (!item || !item.Available || !inventory || !health || health.Dead) return false;
            Refresh();
            if (item.PotionCount > 0)
            {
                if (!economy) return false;
                // 기존 묶음의 여유와 빈 가방 칸만큼 받으며, 못 받은 수량은 바닥에 둡니다.
                int capacity = 0, emptyCells = 0;
                foreach (var stack in potionStacks) capacity += PotionStackLimit - stack.count;
                for (int y = 0; y < rows; y++) for (int x = 0; x < columns; x++)
                    if (Free(Vector2Int.one, new Vector2Int(x, y))) emptyCells++;
                capacity += Mathf.Min(emptyCells, Mathf.Max(0, cards.Length - ids.Count)) * PotionStackLimit;
                int taken = Mathf.Min(item.PotionCount, capacity, int.MaxValue - economy.HealingPotions);
                if (taken <= 0) return false;
                potionLoadoutInitialized = true;
                economy.SetHealingPotions(economy.HealingPotions + taken);
                Refresh();
                item.RemovePotions(taken);
                return true;
            }
            if (!item.Weapon || string.IsNullOrEmpty(item.InstanceId) || inventory.FindInstance(item.InstanceId)
                || ids.Count >= cards.Length) return false;
            var size = WeaponFootprint(item.Weapon);
            for (int y = 0; y < rows; y++) for (int x = 0; x < columns; x++)
            {
                var at = new Vector2Int(x, y);
                if (!Free(size, at)) continue;
                // 공간 확보 후 소유권을 옮겨 가득 찬 가방에서는 아이템이 사라지지 않습니다.
                string id = item.InstanceId;
                positions[id] = at;
                if (!inventory.RestoreWorldWeapon(item.Weapon, id)) { positions.Remove(id); return false; }
                item.Collect();
                return true;
            }
            return false;
        }
    }
}
