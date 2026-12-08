using System;
using System.Collections.Generic;
using UnityEngine;

namespace DogLife
{
    public sealed partial class ValleyInventory
    {
        bool soloLoadoutInitialized;
        [SerializeField, Tooltip("솔로 씬에 배치한 테스트 장비를 쓰며 로비 소지품을 불러오거나 덮어쓰지 않습니다.")]
        bool useSceneLoadout;
        float nextLoadoutCache;
        public const int MaxLoadoutBytes = 65536;

        void InitializeSoloLoadout()
        {
            if (lobbyMode || ValleyNetworkRules.Active || gameObject.scene.path != ValleyFusionRoomService.MatchScene) return;
            // 씬 테스트 장비가 저장된 캐릭터 가방에 섞이지 않게 세션 저장도 시작하지 않습니다.
            if (useSceneLoadout) return;
            string saved = ValleyLoadoutSession.Begin();
            if (!string.IsNullOrEmpty(saved))
            {
                if (!TryValidateLoadout(saved, out var error)) { Debug.LogError("[Valley Loadout] " + error); return; }
                ApplyNetworkSnapshot(saved);
            }
            soloLoadoutInitialized = true;
            CacheSoloLoadout();
        }
        void CacheSoloLoadout()
        {
            if (!soloLoadoutInitialized || ValleyNetworkRules.Active || ValleyLoadoutSession.Finalized) return;
            ValleyLoadoutSession.Confirm(CaptureNetworkSnapshot());
            nextLoadoutCache = Time.unscaledTime + .2f;
        }
        public static void SaveSoloReturn()
        {
            if (!Instance || !Instance.soloLoadoutInitialized || ValleyNetworkRules.Active) return;
            Instance.CacheSoloLoadout();
            ValleyLoadoutSession.Commit();
        }
        void OnApplicationQuit()
        {
            if (soloLoadoutInitialized) SaveSoloReturn();
        }
        // 기본 지급품을 더하지 않고 완전히 대체합니다. 빈 소지품도 유효한 출전 상태입니다.
        public static string EmptyLoadout()
        {
            return JsonUtility.ToJson(new NetworkBag { weapons = Array.Empty<string>(), ids = Array.Empty<string>(),
                slots = new string[2], potions = Array.Empty<string>(), potionSlots = new string[3], placed = Array.Empty<string>(),
                counts = Array.Empty<int>(), xs = Array.Empty<int>(), ys = Array.Empty<int>() });
        }
        public bool TryValidateLoadout(string json, out string error)
        {
            error = "소지품 데이터를 확인할 수 없습니다.";
            if (string.IsNullOrEmpty(json) || System.Text.Encoding.UTF8.GetByteCount(json) > MaxLoadoutBytes) return false;
            NetworkBag data;
            try { data = JsonUtility.FromJson<NetworkBag>(json); }
            catch (ArgumentException) { return false; }
            if (data == null || data.weapons == null || data.ids == null || data.slots == null || data.potions == null
                || data.potionSlots == null || data.placed == null || data.counts == null || data.xs == null || data.ys == null) return false;
            if (data.weapons.Length != data.ids.Length || data.potions.Length != data.counts.Length || data.slots.Length != 2
                || data.potionSlots.Length != 3 || data.placed.Length != data.xs.Length || data.placed.Length != data.ys.Length
                || data.active < 0 || data.active > 1 || data.next < 0 || data.next == int.MaxValue
                || data.weapons.Length + data.potions.Length > columns * rows + 5 || data.placed.Length > columns * rows) return false;
            var catalog = new List<InventoryWeapon>(inventory.OwnedWeapons);
            var resource = Resources.Load<RunWeaponCatalog>("RunWeaponCatalog");
            if (resource) catalog.AddRange(resource.weapons);
            var sizes = new Dictionary<string, Vector2Int>();
            var weaponIds = new HashSet<string>();
            var potionIds = new HashSet<string>();
            for (int i = 0; i < data.ids.Length; i++)
            {
                string id = data.ids[i];
                var weapon = catalog.Find(w => w && w.name == data.weapons[i]);
                if (!weapon || string.IsNullOrEmpty(id) || id.Length > 64 || IsPotion(id) || sizes.ContainsKey(id)) return false;
                sizes.Add(id, WeaponFootprint(weapon)); weaponIds.Add(id);
            }
            int total = 0;
            for (int i = 0; i < data.potions.Length; i++)
            {
                string id = data.potions[i];
                if (string.IsNullOrEmpty(id) || id.Length > 64 || !id.StartsWith(PotionId + ":", StringComparison.Ordinal)
                    || !int.TryParse(id.Substring(PotionId.Length + 1), out int number) || number < 0 || number >= data.next
                    || sizes.ContainsKey(id) || data.counts[i] < 1 || data.counts[i] > PotionStackLimit) return false;
                sizes.Add(id, Vector2Int.one); potionIds.Add(id); total += data.counts[i];
            }
            if (total != data.total) return false;
            var assigned = new HashSet<string>();
            foreach (string id in data.slots)
                if (!string.IsNullOrEmpty(id) && (!weaponIds.Contains(id) || !assigned.Add(id))) return false;
            foreach (string id in data.potionSlots)
                if (!string.IsNullOrEmpty(id) && (!potionIds.Contains(id) || !assigned.Add(id))) return false;
            var occupied = new bool[columns, rows];
            for (int i = 0; i < data.placed.Length; i++)
            {
                string id = data.placed[i]; int x = data.xs[i], y = data.ys[i];
                if (string.IsNullOrEmpty(id) || !sizes.TryGetValue(id, out var size) || !assigned.Add(id)
                    || x < 0 || y < 0 || x > columns - size.x || y > rows - size.y) return false;
                for (int yy = y; yy < y + size.y; yy++) for (int xx = x; xx < x + size.x; xx++)
                { if (occupied[xx, yy]) return false; occupied[xx, yy] = true; }
            }
            if (assigned.Count != sizes.Count) return false;
            error = ""; return true;
        }
    }
}
