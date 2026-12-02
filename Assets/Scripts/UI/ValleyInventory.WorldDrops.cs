using UnityEngine;

namespace DogLife
{
    public sealed partial class ValleyInventory
    {
        [Header("바닥에 내려놓기 — Hierarchy 프리팹 연결")]
        public ValleyWorldItem swordDropPrefab, bowDropPrefab, potionDropPrefab;
        public RectTransform[] inventoryPanels;

        bool OutsideInventory(Vector2 screenPosition)
        {
            if (ValleyCorpseWindow.IsOpen && RectTransformUtility.RectangleContainsScreenPoint(
                (RectTransform)ValleyCorpseWindow.Instance.windowRoot.transform, screenPosition, null)) return false;
            // 장비칸이나 창 안의 여백에 놓은 것은 버리기로 처리하지 않습니다.
            if (inventoryPanels != null && inventoryPanels.Length > 0)
            {
                foreach (var panel in inventoryPanels)
                    if (panel && RectTransformUtility.RectangleContainsScreenPoint(panel, screenPosition, null)) return false;
                return true;
            }
            return !RectTransformUtility.RectangleContainsScreenPoint((RectTransform)windowRoot.transform, screenPosition, null);
        }
        public bool DropWorldItem(string id)
        {
            if(SendNetwork(ValleyNetworkActor.Command.Drop,id))return false;
            if ((!opened && !ValleyNetworkRules.Server) || !inventory || !health || health.Dead || string.IsNullOrEmpty(id)) return false;
            SyncPotionStacks();
            var stack = FindPotionStack(id);
            var weapon = stack == null ? inventory.FindInstance(id) : null;
            var prefab = stack != null ? potionDropPrefab : weapon && weapon.weaponCategory == InventoryWeapon.WeaponCategory.Sword ? swordDropPrefab
                : weapon && weapon.weaponCategory == InventoryWeapon.WeaponCategory.Bow ? bowDropPrefab : null;
            if (!prefab || !TryDropGround(out var ground)) return false;

            // 생성과 착지 위치를 확보한 뒤 소지품을 빼서 실패 시 아이템이 사라지지 않습니다.
            var orientation = Quaternion.FromToRotation(Vector3.up, ground.normal) * Quaternion.Euler(0, inventory.transform.eulerAngles.y, 0);
            var placement = ground.point + ground.normal * .015f;
            ValleyWorldItem dropped;
            if(ValleyNetworkRules.Active)
            {
                var owner=ValleyNetworkRules.Actor(this);
                var obj=owner.Runner.Spawn(prefab.GetComponent<Fusion.NetworkObject>(),placement,orientation,owner.Object.InputAuthority,
                    (runner, spawned)=>{var drop=spawned.GetComponent<ValleyNetworkDrop>();drop.Placement=placement;drop.Orientation=orientation;drop.Owner=owner.Object.InputAuthority.PlayerId;drop.Count=stack!=null?stack.count:0;drop.InstanceId=weapon?id:"";});
                dropped=obj.GetComponent<ValleyWorldItem>();
            }
            else dropped = Instantiate(prefab, placement, orientation);
            int count = stack != null ? stack.count : 0;
            if (stack != null)
            {
                potionStacks.Remove(stack);
                economy.SetHealingPotions(economy.HealingPotions - count);
            }
            else if (!inventory.RemoveInstance(id)) { Destroy(dropped.gameObject); return false; }
            dropped.Initialize(weapon, weapon ? id : null, count, placement);
            Refresh(); return true;
        }
        bool TryDropGround(out RaycastHit ground)
        {
            ground = default;
            var owner = inventory.transform;
            float closest = float.PositiveInfinity;
            bool found = false;
            // 앞쪽으로 보내지 않고 현재 서 있는 위치 바로 아래의 지면만 찾습니다.
            foreach (var hit in Physics.RaycastAll(owner.position + Vector3.up * 1.2f, Vector3.down, 3.7f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (!DropSurface(hit.collider) || hit.normal.y < .6f || hit.point.y > owner.position.y + .75f || hit.distance >= closest) continue;
                closest = hit.distance; ground = hit; found = true;
            }
            return found;
        }
        bool DropSurface(Collider collider)
        {
            return collider && !collider.transform.IsChildOf(inventory.transform) && !collider.GetComponentInParent<CombatHealth>()
                && !collider.GetComponentInParent<ValleyWorldItem>();
        }
    }
}
