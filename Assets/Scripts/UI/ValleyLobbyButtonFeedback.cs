using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DogLife
{
    // Hierarchy에서 만든 버튼과 장식만 움직이며, 참조와 강도는 Inspector에서 연결합니다.
    [DisallowMultipleComponent, RequireComponent(typeof(Button))]
    public sealed class ValleyLobbyButtonFeedback : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler,
        IPointerDownHandler, IPointerUpHandler, IPointerMoveHandler, ISelectHandler, IDeselectHandler
    {
        [SerializeField] Button button;
        [SerializeField] RectTransform visual;
        [SerializeField] Graphic frame, title, subtitle, icon, accent;
        [SerializeField] ValleyLobbyMetalSheen metalSheen;
        [SerializeField] Shadow depthShadow;
        [SerializeField] Color hoverFrame = new Color(1, .97f, .91f, 1);
        [SerializeField] Color hoverInk = new Color(1, .95f, .81f, 1);
        [SerializeField, Range(1, 1.08f)] float hoverScale = 1.02f;
        [SerializeField, Range(.95f, 1)] float pressScale = .985f;
        [SerializeField, Min(.02f)] float responseTime = .12f;
        [SerializeField, Range(0, 1)] float accentOpacity = .8f;
        [SerializeField, Min(.1f)] float sweepDuration = .85f;
        [SerializeField, Min(.02f)] float exitDuration = .24f;
        [SerializeField, Range(0, 8)] float shadowLift = 3;
        Vector3 homeScale, accentScale;
        Color frameColor, titleColor, subtitleColor, iconColor, accentColor;
        Color shadowColor;
        Vector2 shadowDistance, pointer = new Vector2(.5f, .5f), pointerTarget = new Vector2(.5f, .5f);
        float focusAmount, pressAmount;
        float focusVelocity, pressVelocity, sweepProgress = 1;
        bool hovered, selected, pressed, initialized, emphasized;

        // 현재 열린 탭은 마우스를 떼어도 은은한 선택 상태를 유지합니다.
        public void SetEmphasis(bool value)
        {
            if (value && !emphasized && !hovered && !selected) sweepProgress = 0;
            emphasized = value;
        }

        void Awake()
        {
            if (!button || !visual || !frame) return;
            homeScale = visual.localScale;
            frameColor = frame.color;
            if (depthShadow)
            {
                shadowColor = depthShadow.effectColor;
                shadowDistance = depthShadow.effectDistance;
            }
            if (title) titleColor = title.color;
            if (subtitle) subtitleColor = subtitle.color;
            if (icon) iconColor = icon.color;
            if (accent)
            {
                accentColor = accent.color;
                accentScale = accent.rectTransform.localScale;
            }
            initialized = true;
        }

        void Update()
        {
            if (!initialized) return;
            bool available = button.isActiveAndEnabled && button.IsInteractable();
            if (!available) hovered = selected = pressed = false;
            // 일시정지 상태에도 같은 속도로 반응하고, 커서가 떠나면 원래 상태로 돌아갑니다.
            bool focused = available && (hovered || selected || emphasized);
            float dt = Time.unscaledDeltaTime;
            focusAmount = Mathf.SmoothDamp(focusAmount, focused ? 1 : 0, ref focusVelocity,
                (focused ? responseTime : exitDuration) * .5f, Mathf.Infinity, dt);
            pressAmount = Mathf.SmoothDamp(pressAmount, available && pressed ? 1 : 0, ref pressVelocity,
                .045f, Mathf.Infinity, dt);
            sweepProgress = Mathf.Min(1, sweepProgress + dt / Mathf.Max(.1f, sweepDuration));
            pointer = Vector2.Lerp(pointer, pointerTarget, 1 - Mathf.Exp(-dt * 12));
            float scale = Mathf.Lerp(1, hoverScale, focusAmount);
            visual.localScale = homeScale * Mathf.Lerp(scale, pressScale, pressAmount);
            Color tint = Color.Lerp(frameColor, hoverFrame, focusAmount);
            frame.color = Color.Lerp(tint, frameColor * new Color(.82f, .82f, .82f, 1), pressAmount);
            if (title) title.color = Color.Lerp(titleColor, hoverInk, focusAmount);
            if (subtitle) subtitle.color = Color.Lerp(subtitleColor, hoverInk, focusAmount * .7f);
            if (icon) icon.color = Color.Lerp(iconColor, Color.white, focusAmount);
            if (metalSheen) metalSheen.SetState(focusAmount, sweepProgress, pressAmount, pointer);
            if (depthShadow)
            {
                depthShadow.effectDistance = shadowDistance + Vector2.down * shadowLift * focusAmount * (1 - pressAmount);
                Color color = shadowColor;
                color.a = Mathf.Lerp(shadowColor.a, Mathf.Min(.8f, shadowColor.a + .12f), focusAmount) * (1 - pressAmount * .18f);
                depthShadow.effectColor = color;
            }
            if (accent)
            {
                Color color = accentColor;
                color.a = Mathf.Lerp(accentColor.a, accentOpacity, focusAmount) * (1 - pressAmount * .35f);
                accent.color = color;
                Vector3 size = accentScale;
                size.x *= Mathf.Lerp(.55f, 1, focusAmount);
                accent.rectTransform.localScale = size;
            }
        }

        public void OnPointerEnter(PointerEventData e)
        {
            if (!hovered && !selected && !emphasized) sweepProgress = 0;
            hovered = true;
            OnPointerMove(e);
        }
        public void OnPointerExit(PointerEventData e) { hovered = pressed = false; }
        public void OnPointerMove(PointerEventData e)
        {
            if (!visual || !RectTransformUtility.ScreenPointToLocalPointInRectangle(visual, e.position, e.enterEventCamera, out Vector2 local)) return;
            Rect rect = visual.rect;
            pointerTarget = new Vector2(Mathf.Clamp01((local.x - rect.xMin) / Mathf.Max(1, rect.width)),
                Mathf.Clamp01((local.y - rect.yMin) / Mathf.Max(1, rect.height)));
        }
        public void OnPointerDown(PointerEventData e)
        {
            if (e.button == PointerEventData.InputButton.Left) pressed = true;
        }
        public void OnPointerUp(PointerEventData e)
        {
            if (e.button == PointerEventData.InputButton.Left) pressed = false;
        }
        // 마우스 클릭으로 남은 선택 상태가 호버 효과를 고정하지 않게 합니다.
        public void OnSelect(BaseEventData e)
        {
            selected = !(e is PointerEventData);
            if (selected && !hovered)
            {
                sweepProgress = 0;
                pointerTarget = new Vector2(.5f, .5f);
            }
        }
        public void OnDeselect(BaseEventData e) { selected = pressed = false; }
        void OnApplicationFocus(bool focused) { if (!focused) hovered = selected = pressed = false; }

        void OnDisable()
        {
            hovered = selected = pressed = emphasized = false;
            focusAmount = pressAmount = 0;
            focusVelocity = pressVelocity = 0;
            sweepProgress = 1;
            if (!initialized) return;
            if (visual) visual.localScale = homeScale;
            if (frame) frame.color = frameColor;
            if (title) title.color = titleColor;
            if (subtitle) subtitle.color = subtitleColor;
            if (icon) icon.color = iconColor;
            if (metalSheen) metalSheen.SetState(0, 1, 0, new Vector2(.5f, .5f));
            if (depthShadow)
            {
                depthShadow.effectDistance = shadowDistance;
                depthShadow.effectColor = shadowColor;
            }
            if (accent)
            {
                accent.color = accentColor;
                accent.rectTransform.localScale = accentScale;
            }
        }
    }
}
