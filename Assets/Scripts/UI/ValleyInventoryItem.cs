using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DogLife
{
    // 미리 배치한 아이템 카드와 장착칸의 포인터 입력만 전달합니다.
    public sealed class ValleyInventoryItem : MonoBehaviour, IPointerClickHandler, IBeginDragHandler,
        IDragHandler, IEndDragHandler, IPointerEnterHandler, IPointerExitHandler
    {
        public ValleyInventory window;
        public ValleyCorpseWindow corpseWindow;
        public RawImage icon;
        public Text badge;
        public Image highlight;
        public int equipmentSlot = -1;
        public bool readOnly;
        public bool warehouseItem;
        public string ItemId { get; private set; }
        public void Bind(string id)
        {
            ItemId = id;
            var rect = (RectTransform)transform;
            window.PaintIcon(icon, id, rect.sizeDelta - Vector2.one * 12);
            // 무기 장착칸에는 번호를 쓰지 않고 물약에만 보유 수량을 표시합니다.
            if (badge) badge.text = equipmentSlot >= 0 ? "" : window.Badge(id);
            if (highlight) highlight.color = new Color(.70f, .43f, .19f,
                !string.IsNullOrEmpty(id) && equipmentSlot >= 0 && window.inventory.ActiveSlot == equipmentSlot ? .26f : .10f);
        }
        // 상대 카드의 연결은 Inspector에서 지정하며, 장착 대신 가져오기 입력으로 전달합니다.
        public void OnPointerClick(PointerEventData e) { if (readOnly) return; if (corpseWindow) corpseWindow.Click(this, e); else if (window) window.Click(this, e); }
        public void OnBeginDrag(PointerEventData e) { if (readOnly) return; if (corpseWindow) corpseWindow.BeginDrag(this, e); else if (window) window.BeginDrag(this, e); }
        public void OnDrag(PointerEventData e) { if (readOnly) return; if (corpseWindow) corpseWindow.MoveDrag(e); else if (window) window.MoveDrag(e); }
        public void OnEndDrag(PointerEventData e) { if (readOnly) return; if (corpseWindow) corpseWindow.Drop(e); else if (window) window.Drop(e); }
        public void OnPointerEnter(PointerEventData e) { if (readOnly) return; if (corpseWindow) corpseWindow.ShowTooltip(this); else if (window) window.ShowTooltip(ItemId); }
        public void OnPointerExit(PointerEventData e) { if (readOnly) return; if (corpseWindow) corpseWindow.localInventory.HideTooltip(); else if (window) window.HideTooltip(); }
    }
}
