using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DogLife
{
    // 로비 전용 화면입니다. 슬롯·창고·카메라·버튼은 Hierarchy와 Inspector에서 구성합니다.
    [DisallowMultipleComponent]
    public sealed class ValleyLobbyInventoryWindow : MonoBehaviour
    {
        public RectTransform layout;
        public GameObject[] lobbyContent;
        public Camera previewCamera;
        public MeshRenderer previewModel;
        public RawImage previewImage;
        public GameObject previewStage;
        public GameObject[] equippedArtwork;
        public Text[] statValues;
        public CombatHealth playerHealth;
        public PlayerInventory playerInventory;
        public PlayerMotor playerMotor;
        public ValleyInventory itemInteraction;
        bool[] previousVisibility;
        MaterialPropertyBlock previewTint;
        bool opened;
        float nextPreview;
        static ValleyLobbyInventoryWindow active;
        static int consumedEscapeFrame = -1;
        public static bool IsOpen => active && active.opened;
        public static bool BlocksSettingsShortcut => IsOpen || consumedEscapeFrame == Time.frameCount;

        public void Open()
        {
            if (opened || GameSettingsWindow.IsOpen || ValleyCustomLobbyWindow.IsOpen) return;
            previousVisibility = new bool[lobbyContent.Length];
            for (int i = 0; i < lobbyContent.Length; i++)
            {
                if (!lobbyContent[i]) continue;
                previousVisibility[i] = lobbyContent[i].activeSelf;
                lobbyContent[i].SetActive(false);
            }
            opened = true;
            active = this;
            gameObject.SetActive(true);
            transform.SetAsLastSibling();
            RefreshCharacter();
            Fit();
            if (itemInteraction) itemInteraction.OpenLobbyItems(ValleyCharacterProfile.Load());
            nextPreview = 0;
            if (EventSystem.current) EventSystem.current.SetSelectedGameObject(null);
        }

        void RefreshCharacter()
        {
            var profile = ValleyCharacterProfile.Load();
            bool hasCharacter = profile != null;
            if (previewImage) previewImage.enabled = hasCharacter;
            if (previewModel)
            {
                previewModel.enabled = hasCharacter;
                if (hasCharacter)
                {
                    if (previewTint == null) previewTint = new MaterialPropertyBlock();
                    ValleyCharacterProfile.ApplySaved(previewModel, previewTint);
                }
            }
            if (previewStage) previewStage.SetActive(hasCharacter);
            // 아이템 표시와 수량은 실제 가방 상태에서 갱신합니다.
            if (!itemInteraction && equippedArtwork != null)
                foreach (var artwork in equippedArtwork)
                    if (artwork) artwork.SetActive(hasCharacter);
            if (statValues != null)
            {
                foreach (var value in statValues)
                    if (value) value.gameObject.SetActive(hasCharacter);
                // 표시는 로비 플레이어의 기존 설정을 읽고, 임의의 능력치를 저장하지 않습니다.
                if (statValues.Length > 0 && statValues[0] && playerHealth)
                    statValues[0].text = playerHealth.maxHealth.ToString("0.#") + " / " + playerHealth.maxHealth.ToString("0.#");
                if (statValues.Length > 1 && statValues[1])
                    statValues[1].text = playerInventory && playerInventory.EquippedWeapon ? playerInventory.EquippedWeapon.DamageLabel : "—";
                if (statValues.Length > 2 && statValues[2] && playerMotor)
                    statValues[2].text = playerMotor.moveSpeed.ToString("0.#");
            }
        }

        void OnRectTransformDimensionsChange() { if (opened) Fit(); }
        void Fit()
        {
            if (!layout) return;
            var viewport = ((RectTransform)transform).rect.size;
            var size = layout.sizeDelta;
            float scale = Mathf.Min(1, viewport.x * .98f / size.x, viewport.y * .98f / size.y);
            layout.localScale = Vector3.one * scale;
        }

        void Update()
        {
            if (!opened) return;
            if (Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.Tab))
            {
                // 같은 Escape 입력으로 창을 닫은 직후 설정 창이 열리지 않게 합니다.
                consumedEscapeFrame = Time.frameCount;
                Close();
                return;
            }
            // 열린 창에서만 초당 30회 미리보기를 갱신합니다.
            if (previewCamera && previewImage && previewImage.enabled && Time.unscaledTime >= nextPreview)
            {
                nextPreview = Time.unscaledTime + 1f / 30;
                previewCamera.Render();
            }
        }

        public void Close() { if (opened) gameObject.SetActive(false); }
        void OnDisable()
        {
            if (!opened) return;
            opened = false;
            if (itemInteraction) itemInteraction.CloseLobbyItems();
            if (active == this) active = null;
            if (previewStage) previewStage.SetActive(false);
            for (int i = 0; i < lobbyContent.Length; i++)
                if (lobbyContent[i]) lobbyContent[i].SetActive(previousVisibility[i]);
            if (EventSystem.current) EventSystem.current.SetSelectedGameObject(null);
        }
    }
}
