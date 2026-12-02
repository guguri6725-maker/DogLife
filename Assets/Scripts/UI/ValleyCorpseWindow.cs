using UnityEngine;
using UnityEngine.UI;

namespace DogLife
{
    [DefaultExecutionOrder(-90)]
    // 프레임·가방 격자·카드는 Hierarchy에 저장하며 시체의 내용만 읽어서 표시합니다.
    public sealed class ValleyCorpseWindow : MonoBehaviour
    {
        public GameObject windowRoot;
        public ValleyInventory localInventory;
        public ValleyItemPickup interaction;
        public ValleyInventoryItem[] cards;
        public ValleyInventoryItem[] equipmentSlots;
        public Text heading, emptyLabel;
        public Texture2D itemAtlas;
        public Vector2 cellSize = new Vector2(56, 56);
        public static ValleyCorpseWindow Instance { get; private set; }
        public static bool IsOpen => Instance && Instance.opened;
        public static bool BlocksInput => IsOpen || consumedFrame == Time.frameCount;
        static int consumedFrame = -1;
        bool opened;
        SoloPlayerCorpse target;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetState() { Instance = null; consumedFrame = -1; }
        void Awake()
        {
            if (!ValleyNetworkRules.Active) Instance = this;
            if (windowRoot) windowRoot.SetActive(false);
        }
        void Update()
        {
            if (!opened) return;
            if (!target || !target.Available || !localInventory || localInventory.health.Dead
                || !interaction || !interaction.CanReachCorpse(target)
                || GameSettingsWindow.IsOpen || StoryBook.BlocksInput || BossCinematicUI.Hidden || SeasonLoadingScreen.IsLoading
                || Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.F) || Input.GetKeyDown(KeyCode.Tab)) Close();
        }
        public bool Open(SoloPlayerCorpse corpse)
        {
            if (ValleyNetworkRules.Active || !corpse || !corpse.Available || !interaction
                || !localInventory || localInventory.health.Dead || !interaction.CanReachCorpse(corpse)) return false;
            if (opened) Close();
            target = corpse;
            // 내 소지품의 기존 입력·장착 기능을 그대로 사용하며 상대 창을 오른쪽에 함께 엽니다.
            localInventory.SetInspectionLayout(true);
            localInventory.SetOpen(true);
            var entries = corpse.Contents;
            for (int i = 0; i < cards.Length; i++)
            {
                var card = cards[i]; if (!card) continue;
                card.gameObject.SetActive(i < entries.Count);
                if (i >= entries.Count) continue;
                var entry = entries[i]; var rect = (RectTransform)card.transform;
                rect.anchoredPosition = new Vector2(entry.position.x * cellSize.x, -entry.position.y * cellSize.y);
                rect.sizeDelta = Vector2.Scale(entry.size, cellSize);
                ValleyInventory.PaintItemIcon(card.icon, entry.weapon, entry.potions > 0, itemAtlas, rect.sizeDelta - Vector2.one * 12);
                if (card.badge) card.badge.text = entry.potions > 0 ? entry.potions.ToString() : "";
            }
            for (int i = 0; equipmentSlots != null && i < equipmentSlots.Length; i++)
            {
                var card = equipmentSlots[i]; if (!card) continue;
                var entry = i < corpse.Equipment.Count ? corpse.Equipment[i] : null;
                ValleyInventory.PaintItemIcon(card.icon, entry?.weapon, entry != null && entry.potions > 0,
                    itemAtlas, ((RectTransform)card.transform).sizeDelta - Vector2.one * 12);
                if (card.badge) card.badge.text = entry != null && entry.potions > 0 ? entry.potions.ToString() : "";
            }
            if (heading) heading.text = "상대 소지품";
            if (emptyLabel) emptyLabel.gameObject.SetActive(entries.Count == 0);
            opened = true; consumedFrame = Time.frameCount; windowRoot.SetActive(true);
            return true;
        }
        public void Close()
        {
            if (!opened) return;
            opened = false; target = null; consumedFrame = Time.frameCount;
            if (windowRoot) windowRoot.SetActive(false);
            if (localInventory)
            {
                localInventory.SetInspectionLayout(false);
                localInventory.Close();
            }
        }
        void OnDisable() { Close(); }
        void OnDestroy() { if (Instance == this) Instance = null; }
    }
}
