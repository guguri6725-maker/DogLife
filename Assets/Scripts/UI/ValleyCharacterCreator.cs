using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DogLife
{
    [DefaultExecutionOrder(-310)]
    public sealed class ValleyCharacterCreator : MonoBehaviour
    {
        public RectTransform card, cursor;
        public InputField nameField, hexField;
        public Text typeName, feedback;
        public Image portrait, wheel, valueGradient, swatch;
        public Slider brightness;
        public Button previous, next, back, dismiss, create;
        public ValleyCharacterRoster roster;
        public Button launcher;
        public Text nickname;
        public Graphic[] nicknameDecorations;
        public MeshRenderer model;
        public SpriteRenderer previewShadow;
        public Camera previewCamera;

        MaterialPropertyBlock block;
        static ValleyCharacterCreator active;
        static int escapeFrame = -1;
        public static bool BlocksSettingsShortcut => active || escapeFrame == Time.frameCount || ValleyCharacterRoster.BlocksSettingsShortcut || ValleyLobbyInventoryWindow.BlocksSettingsShortcut || ValleyLobbySkillWindow.BlocksSettingsShortcut;
        Vector3 cameraPosition;
        float cameraFov;
        bool framed;
        ValleyCharacterCatalog catalog;
        int selected;
        float hue, saturation, value;
        RectTransform canvasRect;
        Vector2 lastSize;

        // 창과 버튼 이벤트는 Hierarchy/Inspector에서 연결합니다. 여기서는 미리보기 상태만 준비합니다.
        void Initialize()
        {
            if (block != null) return;
            block = new MaterialPropertyBlock();
            canvasRect = (RectTransform)transform;
            catalog = ValleyCharacterCatalog.Shared;
        }

        public void Open()
        {
            if (active || ValleyShopWindow.BlocksSettingsShortcut || ValleyCustomLobbyWindow.IsOpen || GameSettingsWindow.IsOpen) return;
            Initialize();
            if (!roster || !roster.HasFreeSlot) return;
            roster.SuspendForCreation();
            active = this;
            gameObject.SetActive(true);
            if (EventSystem.current) EventSystem.current.SetSelectedGameObject(null);
            // 생성은 기존 캐릭터 편집과 구분해 새 이름과 기본 색상으로 시작합니다.
            selected = 0;
            nameField.SetTextWithoutNotify("");
            ValleyCharacterProfile.TryColor(ValleyCharacterProfile.DraftHex, out var color);
            Color.RGBToHSV(color, out hue, out saturation, out value);
            RefreshType();
            RefreshColor(true);
            // 저장된 캐릭터가 없어도 생성 중인 캐릭터는 미리 보여 줍니다.
            SetPreviewVisible(true);
            if (previewCamera)
            {
                cameraFov = previewCamera.fieldOfView;
                cameraPosition = previewCamera.transform.position;
                framed = true;
            }
            Layout();
        }

        void Layout()
        {
            lastSize = canvasRect.rect.size;
            float scale = Mathf.Min(lastSize.x * .48f / card.sizeDelta.x, lastSize.y * .95f / card.sizeDelta.y);
            card.localScale = Vector3.one * scale;
            if (!framed || !model) return;
            var cam = previewCamera.transform;
            var focus = model.transform.TransformPoint(new Vector3(0, .76f, 0));
            float depth = Vector3.Dot(focus - cameraPosition, cam.forward);
            previewCamera.fieldOfView = 45;
            float halfHeight = depth * Mathf.Tan(previewCamera.fieldOfView * .5f * Mathf.Deg2Rad);
            cam.position = focus - cam.forward * depth + cam.right * (.43f * halfHeight * previewCamera.aspect)
                + cam.up * (.015f * halfHeight);
        }

        void Update()
        {
            if (canvasRect && canvasRect.rect.size != lastSize) Layout();
            if (!Input.GetKeyDown(KeyCode.Escape)) return;
            escapeFrame = Time.frameCount;
            Cancel();
        }

        void Select(int offset)
        {
            int count = catalog.characters.Length;
            selected = (selected + offset + count) % count;
            RefreshType();
            RefreshColor(false);
        }
        public void PreviousCharacter() => Select(-1);
        public void NextCharacter() => Select(1);
        public void ChangeBrightness(float brightnessValue) { value = brightnessValue; RefreshColor(true); }
        public void NameChanged(string _) => ValidateDraft();
        public void FinishHex(string text)
        {
            if (ValleyCharacterProfile.TryColor(text, out var parsed))
                hexField.SetTextWithoutNotify("#" + ColorUtility.ToHtmlStringRGB(parsed));
        }

        void RefreshType()
        {
            var type = catalog.characters[selected];
            typeName.text = type.displayName;
            portrait.sprite = type.portrait;
            previous.interactable = next.interactable = catalog.characters.Length > 1;
        }

        public void SetWheel(float h, float s)
        {
            if (s > .001f) hue = h;
            saturation = s;
            RefreshColor(true);
        }

        public void HexChanged(string text)
        {
            if (ValleyCharacterProfile.TryColor(text, out var color))
            {
                Color.RGBToHSV(color, out float h, out float s, out float v);
                if (s > 0) hue = h;
                if (v > 0) saturation = s;
                value = v;
                RefreshColor(false);
            }
            else ValidateDraft();
        }

        void RefreshColor(bool writeHex)
        {
            Color color = Color.HSVToRGB(hue, saturation, value);
            if (writeHex) hexField.SetTextWithoutNotify("#" + ColorUtility.ToHtmlStringRGB(color));
            swatch.color = color;
            wheel.color = new Color(value, value, value, 1);
            valueGradient.color = Color.HSVToRGB(hue, saturation, 1);
            brightness.SetValueWithoutNotify(value);
            float angle = (.5f - hue) * Mathf.PI * 2;
            cursor.anchoredPosition = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * (wheel.rectTransform.rect.width * .5f * saturation);
            catalog.Apply(model, selected, color, block);
            ValidateDraft();
        }

        void ValidateDraft()
        {
            bool validHex = ValleyCharacterProfile.TryColor(hexField.text, out _);
            feedback.text = validHex ? "" : "HEX는 0–9, A–F 여섯 자리로 입력해 주세요.";
            create.interactable = validHex && !string.IsNullOrWhiteSpace(nameField.text);
        }

        public void RestoreProfile()
        {
            Initialize();
            var saved = ValleyCharacterProfile.Load();
            nickname.supportRichText = false;
            nickname.text = saved?.name ?? "";
            // 이름 그룹의 활성 상태는 로비 창이 관리하므로 Graphic만 숨깁니다.
            // 마지막 캐릭터 삭제와 새 캐릭터 생성 후에도 창 복귀 상태가 유지됩니다.
            nickname.enabled = saved != null;
            if (nicknameDecorations != null)
                foreach (var decoration in nicknameDecorations)
                    if (decoration) decoration.enabled = saved != null;
            SetPreviewVisible(saved != null);
            ValleyCharacterProfile.TryColor(saved?.hex ?? ValleyCharacterProfile.OriginalHex, out var color);
            catalog.Apply(model, catalog.IndexOf(saved?.characterId), color, block);
        }

        void SetPreviewVisible(bool visible)
        {
            // 플레이어 본체는 유지하고 로비 모델과 바닥 그림자만 함께 표시합니다.
            if (model) model.enabled = visible;
            if (previewShadow) previewShadow.enabled = visible;
        }

        public void Commit()
        {
            if (!create.interactable || !ValleyCharacterProfile.TryColor(hexField.text, out var color)) return;
            var profile = new ValleyCharacterProfile {
                name = nameField.text.Trim(), characterId = catalog.characters[selected].id, hex = ColorUtility.ToHtmlStringRGB(color)
            };
            if (!roster.TryCreate(profile)) { feedback.text = "캐릭터는 최대 4마리까지 생성할 수 있습니다."; return; }
            Cancel();
        }

        public void Cancel()
        {
            if (active != this) return;
            CloseForNavigation();
            roster.Open();
        }
        public void CloseForNavigation()
        {
            if (active != this) return;
            active = null;
            RestoreProfile();
            if (framed && previewCamera)
            {
                previewCamera.transform.position = cameraPosition;
                previewCamera.fieldOfView = cameraFov;
            }
            framed = false;
            gameObject.SetActive(false);
            if (EventSystem.current && launcher) EventSystem.current.SetSelectedGameObject(launcher.gameObject);
        }
    }
}
