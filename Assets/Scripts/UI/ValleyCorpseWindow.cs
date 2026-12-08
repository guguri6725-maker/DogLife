using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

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
        // Only the local network player needs the inspection grid. Copy the scene's authored
        // view so the solo and multiplayer buttons, layout and item slots stay identical.
        public void BindLocalNetworkView(ValleyCorpseWindow source)
        {
            windowRoot = Instantiate(source.windowRoot, localInventory.windowRoot.transform, false);
            windowRoot.SetActive(false);
            var originals = source.windowRoot.GetComponentsInChildren<ValleyInventoryItem>(true);
            var copies = windowRoot.GetComponentsInChildren<ValleyInventoryItem>(true);
            cards = System.Array.ConvertAll(source.cards, card => copies[System.Array.IndexOf(originals, card)]);
            equipmentSlots = System.Array.ConvertAll(source.equipmentSlots, card => copies[System.Array.IndexOf(originals, card)]);
            foreach (var card in copies) { card.window = localInventory; card.corpseWindow = this; }
            var labels = source.windowRoot.GetComponentsInChildren<Text>(true);
            var newLabels = windowRoot.GetComponentsInChildren<Text>(true);
            heading = source.heading ? newLabels[System.Array.IndexOf(labels, source.heading)] : null;
            emptyLabel = source.emptyLabel ? newLabels[System.Array.IndexOf(labels, source.emptyLabel)] : null;
            itemAtlas = source.itemAtlas; cellSize = source.cellSize;
            foreach (var button in windowRoot.GetComponentsInChildren<Button>(true))
                for (int i = 0; i < button.onClick.GetPersistentEventCount(); i++)
                    if (button.onClick.GetPersistentTarget(i) == source && button.onClick.GetPersistentMethodName(i) == nameof(Close))
                    {
                        button.onClick.SetPersistentListenerState(i, UnityEngine.Events.UnityEventCallState.Off);
                        button.onClick.AddListener(Close);
                    }
            Instance = this;
        }
        int displayedRevision;
        bool opened;
        SoloPlayerCorpse target;
        SoloPlayerCorpse.BagEntry draggedEntry;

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
            else if (displayedRevision != target.ContentsRevision)
            {
                draggedEntry = null; localInventory.EndDrag(); localInventory.HideTooltip();
                RefreshContents();
            }
        }
        public bool Open(SoloPlayerCorpse corpse)
        {
            if (!corpse || !corpse.Available || !interaction
                || !localInventory || localInventory.health.Dead || !interaction.CanReachCorpse(corpse)) return false;
            if (opened) Close();
            target = corpse;
            // 내 소지품의 기존 입력·장착 기능을 그대로 사용하며 상대 창을 오른쪽에 함께 엽니다.
            localInventory.SetInspectionLayout(true);
            localInventory.SetOpen(true);
            RefreshContents();
            opened = true; consumedFrame = Time.frameCount; windowRoot.SetActive(true);
            return true;
        }
        // 장착 슬롯의 빈자리는 유지하고 가방에서는 가져간 카드만 숨깁니다.
        void RefreshContents()
        {
            var corpse = target;
            if (!corpse) return;
            displayedRevision = corpse.ContentsRevision;
            var entries = corpse.Contents;
            bool anyBagItem = false;
            for (int i = 0; i < cards.Length; i++)
            {
                var card = cards[i]; if (!card) continue;
                bool hasItem = i < entries.Count && entries[i] != null && entries[i].HasItem;
                card.gameObject.SetActive(hasItem);
                if (!hasItem) continue;
                anyBagItem = true;
                var entry = entries[i]; var rect = (RectTransform)card.transform;
                rect.anchoredPosition = new Vector2(entry.position.x * cellSize.x, -entry.position.y * cellSize.y);
                rect.sizeDelta = Vector2.Scale(entry.size, cellSize);
                ValleyInventory.PaintItemIcon(card.icon, entry.weapon, entry.potions > 0, itemAtlas, rect.sizeDelta - Vector2.one * 12,
                    localInventory ? localInventory.axeIcon : null);
                if (card.badge) card.badge.text = entry.potions > 0 ? entry.potions.ToString() : "";
            }
            for (int i = 0; equipmentSlots != null && i < equipmentSlots.Length; i++)
            {
                var card = equipmentSlots[i]; if (!card) continue;
                var entry = i < corpse.Equipment.Count ? corpse.Equipment[i] : null;
                ValleyInventory.PaintItemIcon(card.icon, entry?.weapon, entry != null && entry.potions > 0,
                    itemAtlas, ((RectTransform)card.transform).sizeDelta - Vector2.one * 12,
                    localInventory ? localInventory.axeIcon : null);
                if (card.badge) card.badge.text = entry != null && entry.potions > 0 ? entry.potions.ToString() : "";
            }
            if (heading) heading.text = "상대 소지품";
            if (emptyLabel) emptyLabel.gameObject.SetActive(!anyBagItem);
        }
        SoloPlayerCorpse.BagEntry EntryFor(ValleyInventoryItem card)
        {
            if (!opened || !target || !target.Available || !card) return null;
            int i = System.Array.IndexOf(cards, card);
            if (i >= 0) return i < target.Contents.Count ? target.Contents[i] : null;
            i = System.Array.IndexOf(equipmentSlots, card);
            return i >= 0 && i < target.Equipment.Count ? target.Equipment[i] : null;
        }
        public void Click(ValleyInventoryItem card, PointerEventData e)
        {
            if (e.dragging || draggedEntry != null || e.button != PointerEventData.InputButton.Right) return;
            var entry = EntryFor(card);
            if (target && target.TryTake(entry, localInventory)) { RefreshContents(); localInventory.HideTooltip(); }
        }
        public void BeginDrag(ValleyInventoryItem card, PointerEventData e)
        {
            var entry = EntryFor(card);
            if (entry == null || !entry.HasItem || e.button != PointerEventData.InputButton.Left) return;
            draggedEntry = entry; localInventory.BeginCorpseDrag(entry, e);
        }
        public void MoveDrag(PointerEventData e) { if (draggedEntry != null) localInventory.MoveDrag(e); }
        public void Drop(PointerEventData e)
        {
            if (draggedEntry == null) return;
            if (opened && target && localInventory.CorpseDropCell(e.position, draggedEntry, out var cell)
                && target.TryTake(draggedEntry, localInventory, cell)) RefreshContents();
            draggedEntry = null; localInventory.EndDrag(); localInventory.HideTooltip();
        }
        public void ShowTooltip(ValleyInventoryItem card)
        {
            if (draggedEntry == null) localInventory.ShowCorpseTooltip(EntryFor(card));
        }
        public void Close()
        {
            if (!opened) return;
            if (ValleyNetworkRules.Active) ValleyNetworkActor.Local?.EndCorpseSearch();
            opened = false; target = null; consumedFrame = Time.frameCount;
            draggedEntry = null;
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
