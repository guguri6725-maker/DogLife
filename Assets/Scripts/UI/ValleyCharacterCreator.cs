using System.Collections.Generic;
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

        readonly List<GameObject> hidden = new List<GameObject>();
        MaterialPropertyBlock block;
        static ValleyCharacterCreator active;
        static int escapeFrame = -1;
        public static bool BlocksSettingsShortcut => active || escapeFrame == Time.frameCount;
        Button launcher;
        Text nickname;
        MeshRenderer model;
        Camera previewCamera;
        Vector3 cameraPosition;
        float cameraFov;
        bool framed;
        string originalName;
        ValleyCharacterCatalog catalog;
        int selected;
        float hue, saturation, value;
        RectTransform canvasRect;
        Vector2 lastSize;

        public void Bind(Button button, Text label, MeshRenderer renderer, Camera camera)
        {
            block = new MaterialPropertyBlock();
            launcher = button;
            nickname = label;
            model = renderer;
            previewCamera = camera;
            canvasRect = (RectTransform)transform.parent;
            originalName = label.text;
            catalog = ValleyCharacterCatalog.Shared;
            launcher.onClick.AddListener(Open);
            previous.onClick.AddListener(() => Select(-1));
            next.onClick.AddListener(() => Select(1));
            dismiss.onClick.AddListener(Cancel);
            back.onClick.AddListener(Cancel);
            create.onClick.AddListener(Commit);
            brightness.onValueChanged.AddListener(v => { value = v; RefreshColor(true); });
            nameField.onValueChanged.AddListener(_ => ValidateDraft());
            hexField.onValueChanged.AddListener(HexChanged);
            hexField.onEndEdit.AddListener(text => {
                if (ValleyCharacterProfile.TryColor(text, out var parsed))
                    hexField.SetTextWithoutNotify("#" + ColorUtility.ToHtmlStringRGB(parsed));
            });
            RestoreProfile();
            gameObject.SetActive(false);
        }

        void OnDestroy()
        {
            if (launcher) launcher.onClick.RemoveListener(Open);
        }

        public void Open()
        {
            if (active || ValleyShopWindow.BlocksSettingsShortcut || ValleyCustomLobbyWindow.IsOpen || GameSettingsWindow.IsOpen) return;
            active = this;
            hidden.Clear();
            foreach (Transform child in canvasRect)
            {
                if (child == transform || !child.gameObject.activeSelf || !child.TryGetComponent<Graphic>(out _)) continue;
                hidden.Add(child.gameObject);
                child.gameObject.SetActive(false);
            }
            transform.SetAsLastSibling();
            gameObject.SetActive(true);
            if (EventSystem.current) EventSystem.current.SetSelectedGameObject(null);
            var saved = ValleyCharacterProfile.Load();
            selected = catalog.IndexOf(saved?.characterId);
            nameField.SetTextWithoutNotify(saved?.name ?? "");
            ValleyCharacterProfile.TryColor(saved?.hex ?? ValleyCharacterProfile.DraftHex, out var color);
            Color.RGBToHSV(color, out hue, out saturation, out value);
            RefreshType();
            RefreshColor(true);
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

        void HexChanged(string text)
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

        void RestoreProfile()
        {
            var saved = ValleyCharacterProfile.Load();
            nickname.supportRichText = false;
            nickname.text = saved?.name ?? originalName;
            ValleyCharacterProfile.TryColor(saved?.hex ?? ValleyCharacterProfile.OriginalHex, out var color);
            catalog.Apply(model, catalog.IndexOf(saved?.characterId), color, block);
        }

        void Commit()
        {
            if (!create.interactable || !ValleyCharacterProfile.TryColor(hexField.text, out var color)) return;
            new ValleyCharacterProfile {
                name = nameField.text.Trim(), characterId = catalog.characters[selected].id, hex = ColorUtility.ToHtmlStringRGB(color)
            }.Save();
            Cancel();
        }

        public void Cancel()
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
            foreach (var child in hidden) if (child) child.SetActive(true);
            hidden.Clear();
            gameObject.SetActive(false);
            if (EventSystem.current && launcher) EventSystem.current.SetSelectedGameObject(launcher.gameObject);
        }
    }
}
