using System.Collections.Generic;
using UnityEngine;

namespace DogLife
{
    // 모델은 Hierarchy 프리팹을 사용하고, 가까운 아이템 검색용 목록만 유지합니다.
    public sealed class ValleyWorldItem : MonoBehaviour
    {
        static readonly List<ValleyWorldItem> activeItems = new List<ValleyWorldItem>();
        public static IReadOnlyList<ValleyWorldItem> ActiveItems => activeItems;
        public InventoryWeapon Weapon { get; private set; }
        public string InstanceId { get; private set; }
        public int PotionCount { get; private set; }
        public bool Available => initialized && !collected && isActiveAndEnabled && (Weapon || PotionCount > 0);
        public Vector3 PromptPosition => transform.position + promptOffset;
        // F 안내 그림 대신 실제 아이템 모델의 중심으로 조준 우선순위를 비교합니다.
        public Vector3 AimPosition => transform.position + aimOffset;
        bool initialized, collected;
        Vector3 promptOffset = Vector3.up * .4f;
        Vector3 aimOffset;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetItems() { activeItems.Clear(); }
        void OnEnable() { if (initialized && !collected && !activeItems.Contains(this)) activeItems.Add(this); }
        void OnDisable() { activeItems.Remove(this); }
        void OnDestroy() { activeItems.Remove(this); }

        public void Initialize(InventoryWeapon weapon, string id, int potions, Vector3 position)
        {
            Weapon = weapon; InstanceId = id; PotionCount = Mathf.Max(0, potions);
            // 던지기나 낙하 이동 없이 처음부터 발밑 지면에 놓고 정보만 보관합니다.
            transform.position = position;
            var renderers = GetComponentsInChildren<Renderer>();
            if (renderers.Length > 0)
            {
                var bounds = renderers[0].bounds;
                for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);
                promptOffset = new Vector3(bounds.center.x, bounds.max.y + .08f, bounds.center.z) - position;
                aimOffset = bounds.center - position;
            }
            initialized = true; collected = false;
            if (isActiveAndEnabled && !activeItems.Contains(this)) activeItems.Add(this);
        }
        public void ApplyNetworkCount(int value) { PotionCount=Mathf.Max(0,value); }
        public void RemovePotions(int count)
        {
            PotionCount = Mathf.Max(0, PotionCount - Mathf.Max(0, count));
            if (PotionCount == 0) Collect();
        }
        public void Collect()
        {
            // Destroy가 다음 프레임에 처리되어도 같은 아이템을 두 번 획득하지 않습니다.
            collected = true;
            var net=GetComponent<ValleyNetworkDrop>(); if(net&&net.Object&&net.Object.IsValid){net.Remove();return;}
            gameObject.SetActive(false);
            Destroy(gameObject);
        }
    }
}
