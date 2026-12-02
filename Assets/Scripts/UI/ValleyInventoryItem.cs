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
        public RawImage icon;
        public Text badge;
        public Image highlight;
        public int equipmentSlot = -1;
        public bool readOnly;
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
        // 시체 카드에서는 장착·드롭·소모 입력을 전달하지 않습니다.
        public void OnPointerClick(PointerEventData e) { if (!readOnly && window) window.Click(this, e); }
        public void OnBeginDrag(PointerEventData e) { if (!readOnly && window) window.BeginDrag(this, e); }
        public void OnDrag(PointerEventData e) { if (!readOnly && window) window.MoveDrag(e); }
        public void OnEndDrag(PointerEventData e) { if (!readOnly && window) window.Drop(e); }
        public void OnPointerEnter(PointerEventData e) { if (!readOnly && window) window.ShowTooltip(ItemId); }
        public void OnPointerExit(PointerEventData e) { if (!readOnly && window) window.HideTooltip(); }
    }
}
