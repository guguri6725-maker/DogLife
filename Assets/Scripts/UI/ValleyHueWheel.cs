using UnityEngine;
using UnityEngine.EventSystems;

namespace DogLife
{
    public sealed class ValleyHueWheel : MonoBehaviour, IPointerDownHandler, IDragHandler
    {
        public ValleyCharacterCreator creator;

        public void OnPointerDown(PointerEventData data) => Pick(data);
        public void OnDrag(PointerEventData data) => Pick(data);

        void Pick(PointerEventData data)
        {
            if (data.button != PointerEventData.InputButton.Left) return;
            var area = (RectTransform)transform;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(area, data.position, data.pressEventCamera, out var point)) return;
            var delta = (point - area.rect.center) / (area.rect.width * .5f);
            float hue = Mathf.Repeat(.5f - Mathf.Atan2(delta.y, delta.x) / (2 * Mathf.PI), 1);
            creator.SetWheel(hue, Mathf.Clamp01(delta.magnitude));
        }
    }
}
