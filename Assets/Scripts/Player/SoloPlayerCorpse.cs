using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace DogLife
{
    // 솔로 시체의 가방 스냅샷과 쓰러진 몸을 유지합니다. 테스트 몸체는 Hierarchy에 배치합니다.
    public sealed class SoloPlayerCorpse : MonoBehaviour
    {
        [Serializable] public sealed class BagEntry
        {
            public InventoryWeapon weapon;
            [Range(0, 3)] public int potions;
            public Vector2Int position;
            public Vector2Int size = Vector2Int.one;
            [HideInInspector] public string instanceId;
            public bool HasItem => weapon || potions > 0;
        }
        public CombatHealth health;
        public ValleyInventory inventoryUI;
        public MeshRenderer bodyRenderer;
        public ShibaParticleAnimation animationPose;
        public bool startAsCorpse;
        public BagEntry[] testBag = Array.Empty<BagEntry>();
        public BagEntry[] testEquipment = new BagEntry[5];
        public string ownerName = "플레이어";
        public bool IsCorpse { get; private set; }
        public bool Available => IsCorpse && isActiveAndEnabled && (!ValleyNetworkRules.Active || (Actor && Actor.Ready));
        public ValleyNetworkActor Actor { get; private set; }
        public int ContentsRevision { get; private set; }
        public IReadOnlyList<BagEntry> Contents => contents;
        public IReadOnlyList<BagEntry> Equipment => equipment;
        public Vector3 PromptPosition => (bodyRenderer ? bodyRenderer.transform.position : transform.position) + Vector3.up * .4f;
        static readonly HashSet<SoloPlayerCorpse> active = new HashSet<SoloPlayerCorpse>();
        public static IEnumerable<SoloPlayerCorpse> Active => active;
        BagEntry[] contents = Array.Empty<BagEntry>();
        BagEntry[] equipment = Array.Empty<BagEntry>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetState() { active.Clear(); }
        void Awake()
        {
            if (ValleyNetworkRules.Active && startAsCorpse) { gameObject.SetActive(false); return; }
            Actor = GetComponentInParent<ValleyNetworkActor>();
            if (health) health.Died += OnDeath;
        }
        void Start()
        {
            if (!startAsCorpse || ValleyNetworkRules.Active) return;
            // 테스트 원본도 복사해 조사·획득 결과가 다음 플레이에 남지 않게 합니다.
            contents = CopyEntries(testBag); equipment = CopyEntries(testEquipment); Register();
            if (bodyRenderer && animationPose)
            {
                var properties = new MaterialPropertyBlock();
                bodyRenderer.GetPropertyBlock(properties);
                animationPose.WriteCorpsePose(properties);
                bodyRenderer.SetPropertyBlock(properties);
            }
        }
        void Register() { IsCorpse = true; active.Add(this); }
        static BagEntry[] CopyEntries(BagEntry[] source)
        {
            var result = new BagEntry[source.Length];
            for (int i = 0; i < source.Length; i++)
            {
                var entry = source[i]; if (entry == null) continue;
                result[i] = new BagEntry { weapon = entry.weapon, potions = entry.potions, position = entry.position,
                    size = entry.weapon ? ValleyInventory.WeaponFootprint(entry.weapon) : Vector2Int.one,
                    instanceId = Guid.NewGuid().ToString("N") };
            }
            return result;
        }
        public void BeginNetworkDeath(bool authority)
        {
            if (IsCorpse) return;
            Register();
            RefreshNetworkContents();
            animationPose.BeginDeath();
            var capsule = GetComponent<CapsuleCollider>();
            var body = GetComponent<Rigidbody>();
            capsule.enabled = true;
            capsule.isTrigger = !authority;
            body.isKinematic = !authority;
            if (authority)
            {
                body.useGravity = true;
                StartCoroutine(SettleBody());
            }
        }

        public void RefreshNetworkContents()
        {
            if (!IsCorpse || !inventoryUI) return;
            contents = inventoryUI.CaptureCorpseBag();
            equipment = inventoryUI.CaptureCorpseEquipment();
            ContentsRevision++;
        }

        public BagEntry FindEntry(string id)
        {
            foreach (var item in contents) if (item != null && item.HasItem && item.instanceId == id) return item;
            foreach (var item in equipment) if (item != null && item.HasItem && item.instanceId == id) return item;
            return null;
        }

        public bool TryTake(BagEntry entry, ValleyInventory receiver, Vector2Int? cell = null)
        {
            if (ValleyNetworkRules.Active)
            {
                if (!Available || entry == null || !entry.HasItem || !receiver) return false;
                var player = ValleyNetworkRules.Actor(receiver);
                if (!player || !player.IsLocal || player == Actor) return false;
                player.RequestCorpseItem(this, entry.instanceId, cell);
                return false; // Both inventories refresh from the confirmed host revision.
            }
            return Transfer(entry, receiver, cell, true);
        }

        internal bool Transfer(BagEntry entry, ValleyInventory receiver, Vector2Int? cell, bool checkCamera)
        {
            if (!Available || entry == null || !entry.HasItem || !receiver || receiver == inventoryUI
                || (Array.IndexOf(contents, entry) < 0 && Array.IndexOf(equipment, entry) < 0)) return false;
            var interaction = receiver.GetComponent<ValleyItemPickup>();
            if (!interaction || !interaction.CanReachCorpse(this, checkCamera)) return false;
            int taken = receiver.ReceiveCorpseItem(entry, cell);
            if (taken <= 0) return false;
            if (inventoryUI) inventoryUI.RemoveCorpseItem(entry, taken);
            ContentsRevision++;
            // 같은 카드의 반복 클릭으로 복제되지 않도록 성공한 수량만 시체에서 즉시 뺍니다.
            if (entry.weapon) entry.weapon = null;
            else entry.potions = Mathf.Max(0, entry.potions - taken);
            return true;
        }
        void OnDeath()
        {
            if (ValleyNetworkRules.Active || IsCorpse) return;
            contents = inventoryUI ? inventoryUI.CaptureCorpseBag() : Array.Empty<BagEntry>();
            equipment = inventoryUI ? inventoryUI.CaptureCorpseEquipment() : Array.Empty<BagEntry>();
            if (inventoryUI) inventoryUI.Close();
            Register();
            var motor = GetComponent<PlayerMotor>();
            var combat = GetComponent<BasicWeaponCombat>();
            if (combat) combat.Cancel();
            var potion = GetComponent<ValleyPotionUse>();
            if (potion) potion.Deselect();
            if (motor) { motor.StopForAttack(); motor.readInput = false; motor.enabled = false; }
            var weapons = GetComponent<PlayerWeapons>();
            if (weapons) weapons.readInput = false;
            if (animationPose) animationPose.BeginDeath();
            StartCoroutine(SettleBody());
        }
        IEnumerator SettleBody()
        {
            // 공중에서 죽어도 먼저 바닥에 떨어집니다. 안착 후에는 시체가 밀려나지 않습니다.
            var body = GetComponent<Rigidbody>();
            var capsule = GetComponent<CapsuleCollider>();
            if (!body || !capsule) yield break;
            body.linearVelocity = new Vector3(0, Mathf.Min(0, body.linearVelocity.y), 0);
            var motor = GetComponent<PlayerMotor>();
            int layers = motor ? motor.groundMask.value | 1 : Physics.DefaultRaycastLayers;
            for (;;)
            {
                yield return new WaitForFixedUpdate();
                var bounds = capsule.bounds;
                float nearest = float.PositiveInfinity;
                foreach (var hit in Physics.RaycastAll(bounds.center, Vector3.down, bounds.extents.y + .12f, layers, QueryTriggerInteraction.Ignore))
                {
                    if (hit.transform.IsChildOf(transform) || hit.collider.GetComponentInParent<CombatHealth>() || hit.normal.y <= .4f) continue;
                    nearest = Mathf.Min(nearest, hit.distance);
                }
                if (float.IsFinite(nearest) && body.linearVelocity.y <= .5f)
                {
                    body.position += Vector3.up * (bounds.extents.y - nearest);
                    break;
                }
            }
            body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero;
            body.isKinematic = true;
            // Trigger도 bounds를 유지하므로 기존 영혼 몸체의 발 높이는 변하지 않습니다.
            capsule.isTrigger = true;
        }
        void OnEnable() { if (IsCorpse) active.Add(this); }
        void OnDisable() { active.Remove(this); }
        void OnDestroy() { active.Remove(this); if (health) health.Died -= OnDeath; }
    }
}
