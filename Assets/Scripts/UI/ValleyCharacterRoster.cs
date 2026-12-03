using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DogLife
{
    // SpringValley 전용 4칸 목록입니다. 카드와 버튼은 씬에 배치하고 Inspector에서 연결합니다.
    [DefaultExecutionOrder(-320)]
    public sealed class ValleyCharacterRoster : MonoBehaviour
    {
        [Serializable] public sealed class Card
        {
            public Button button;
            public Image portrait, frame;
            public Text nickname, status;
            public GameObject emptyState;
        }
        [Serializable] sealed class Collection
        {
            public ValleyCharacterProfile[] characters = Array.Empty<ValleyCharacterProfile>();
            public int selected;
        }
        const string SaveKey = "SpringValley.Characters.v1";
        // 인게임이 읽는 SpringValley 선택 캐릭터의 기존 저장 키입니다.
        const string ActiveProfileKey = "DogLife.Valley.Character.v1";
        const int Capacity = 4;
        public GameObject listRoot;
        public RectTransform layout;
        public ValleyCharacterCreator creator;
        public Button createButton;
        public Text capacityLabel;
        public Card[] cards;
        public GameObject[] lobbyContent;
        public Camera previewCamera;
        public MeshRenderer previewModel;
        public float previewFieldOfView = 45;
        public Vector2 previewFocus = new Vector2(.32f, .47f);
        public GameObject deleteDialog;
        public RectTransform deleteLayout;
        public Text deleteName;
        public Button deleteCancelButton;
        public Button deleteButton;
        Collection data;
        int pendingDelete = -1;
        ValleyCharacterProfile pendingProfile;
        bool contentHidden, opened;
        bool previewFramed;
        Vector3 originalCameraPosition;
        float originalCameraFov;
        bool[] previousVisibility;
        static ValleyCharacterRoster active;
        static int escapeFrame = -1;
        public static bool BlocksSettingsShortcut => active || escapeFrame == Time.frameCount;
        public bool HasFreeSlot { get { Load(); return data.characters.Length < Capacity; } }

        void Start() { Load(); CancelDelete(); listRoot.SetActive(false); creator.RestoreProfile(); }
        void Load()
        {
            if (data != null) return;
            try { data = JsonUtility.FromJson<Collection>(PlayerPrefs.GetString(SaveKey, "")); }
            catch (ArgumentException) { }
            if (data == null || data.characters == null) data = new Collection();
            if (data.characters.Length == 0 && !PlayerPrefs.HasKey(SaveKey))
            {
                // 기존에 생성한 한 마리는 첫 슬롯으로 이어받아 덮어쓰지 않습니다.
                var legacy = ValleyCharacterProfile.Load();
                if (legacy != null) data.characters = new[] { legacy };
            }
            data.selected = Mathf.Clamp(data.selected, 0, Mathf.Max(0, data.characters.Length - 1));
            // 기존 캐릭터는 외형과 이름을 보존한 채 소지품 구분 ID만 추가합니다.
            bool migrated = false;
            foreach (var profile in data.characters)
                if (string.IsNullOrEmpty(profile.inventoryId)) { profile.EnsureInventoryId(); migrated = true; }
            if (migrated)
            {
                PlayerPrefs.SetString(SaveKey, JsonUtility.ToJson(data));
                if (data.characters.Length > 0) data.characters[data.selected].Save();
            }
        }
        public void Open()
        {
            if (GameSettingsWindow.IsOpen || ValleyCustomLobbyWindow.IsOpen || ValleyShopWindow.BlocksSettingsShortcut) return;
            Load(); CancelDelete(); HideLobbyContent(); opened = true; active = this;
            BeginPreview();
            listRoot.SetActive(true); Refresh(); Fit();
            if (EventSystem.current) EventSystem.current.SetSelectedGameObject(null);
        }
        public void Close()
        {
            creator.CloseForNavigation();
            CancelDelete();
            EndPreview();
            opened = false; if (active == this) active = null;
            listRoot.SetActive(false);
            if (contentHidden)
                for (int i = 0; i < lobbyContent.Length; i++) if (lobbyContent[i]) lobbyContent[i].SetActive(previousVisibility[i]);
            contentHidden = false;
        }
        public void CreateCharacter() { if (pendingDelete < 0 && HasFreeSlot) creator.Open(); }
        public void SuspendForCreation()
        {
            // 생성 창이 로비 카메라를 기준으로 저장하도록 목록 미리보기를 먼저 되돌립니다.
            EndPreview();
            CancelDelete();
            HideLobbyContent(); opened = false; if (active == this) active = null;
            listRoot.SetActive(false);
        }
        void HideLobbyContent()
        {
            if (contentHidden) return;
            previousVisibility = new bool[lobbyContent.Length];
            for (int i = 0; i < lobbyContent.Length; i++)
                if (lobbyContent[i]) { previousVisibility[i] = lobbyContent[i].activeSelf; lobbyContent[i].SetActive(false); }
            contentHidden = true;
        }
        public bool TryCreate(ValleyCharacterProfile profile)
        {
            if (pendingDelete >= 0 || !HasFreeSlot || profile == null || string.IsNullOrWhiteSpace(profile.name)
                || !ValleyCharacterProfile.TryColor(profile.hex, out _)) return false;
            int slot = data.characters.Length;
            Array.Resize(ref data.characters, slot + 1); data.characters[slot] = profile;
            SelectCharacter(slot); return true;
        }
        public void SelectCharacter(int slot)
        {
            Load(); if (pendingDelete >= 0 || slot < 0 || slot >= data.characters.Length) return;
            data.selected = slot;
            data.characters[slot].EnsureInventoryId();
            PlayerPrefs.SetString(SaveKey, JsonUtility.ToJson(data));
            data.characters[slot].Save();
            creator.RestoreProfile(); Refresh();
        }
        public void RequestDeleteSelected() { Load(); RequestDelete(data.selected); }
        void RequestDelete(int slot)
        {
            Load();
            if (!opened || pendingDelete >= 0 || !deleteDialog || slot < 0 || slot >= data.characters.Length) return;
            pendingDelete = slot;
            pendingProfile = data.characters[slot];
            deleteName.supportRichText = false;
            deleteName.text = pendingProfile.name;
            deleteDialog.SetActive(true);
            if (EventSystem.current && deleteCancelButton)
                EventSystem.current.SetSelectedGameObject(deleteCancelButton.gameObject);
        }
        public void CancelDelete()
        {
            pendingDelete = -1;
            pendingProfile = null;
            if (deleteDialog) deleteDialog.SetActive(false);
            if (EventSystem.current) EventSystem.current.SetSelectedGameObject(null);
        }
        public void ConfirmDelete()
        {
            // 확인 창을 연 뒤 목록이 바뀌더라도 다른 캐릭터를 지우지 않습니다.
            if (!opened || pendingDelete < 0 || pendingDelete >= data.characters.Length
                || !ReferenceEquals(data.characters[pendingDelete], pendingProfile)) { CancelDelete(); return; }
            int removed = pendingDelete;
            ValleyActiveSkills.Forget(pendingProfile.inventoryId);
            var remaining = new ValleyCharacterProfile[data.characters.Length - 1];
            Array.Copy(data.characters, 0, remaining, 0, removed);
            Array.Copy(data.characters, removed + 1, remaining, removed, remaining.Length - removed);
            if (removed < data.selected) data.selected--;
            data.characters = remaining;
            data.selected = Mathf.Clamp(data.selected, 0, Mathf.Max(0, remaining.Length - 1));
            CancelDelete();
            if (remaining.Length > 0) SelectCharacter(data.selected);
            else
            {
                // 마지막 한 마리를 삭제하면 이전 단일 캐릭터 저장값도 비워 재등장하지 않게 합니다.
                PlayerPrefs.SetString(SaveKey, JsonUtility.ToJson(data));
                PlayerPrefs.DeleteKey(ActiveProfileKey);
                PlayerPrefs.Save();
                creator.RestoreProfile(); Refresh();
            }
        }
        void Refresh()
        {
            var catalog = ValleyCharacterCatalog.Shared;
            for (int i = 0; i < cards.Length; i++)
            {
                var card = cards[i]; bool occupied = i < data.characters.Length;
                var profile = occupied ? data.characters[i] : null;
                bool selected = occupied && i == data.selected;
                card.button.interactable = occupied;
                card.nickname.supportRichText = false;
                card.nickname.text = occupied ? profile.name : "빈 슬롯";
                card.status.text = occupied ? catalog.characters[catalog.IndexOf(profile.characterId)].displayName : "";
                card.frame.color = selected ? Color.white : new Color(.75f, .66f, .53f, occupied ? 1 : .7f);
                // 빈 슬롯의 +와 안내는 씬에 배치한 별도 그룹으로 보여 줍니다.
                if (card.emptyState) card.emptyState.SetActive(!occupied);
                card.portrait.enabled = occupied;
                card.nickname.enabled = occupied;
                card.status.enabled = occupied;
                card.portrait.sprite = catalog.characters[catalog.IndexOf(profile?.characterId)].portrait;
                if (occupied && ValleyCharacterProfile.TryColor(profile.hex, out var tint))
                    card.portrait.color = Color.Lerp(Color.white, tint, .55f);
                else card.portrait.color = new Color(.7f, .65f, .56f, .16f);
            }
            createButton.interactable = HasFreeSlot;
            if (deleteButton) deleteButton.interactable = data.characters.Length > 0;
            capacityLabel.text = data.characters.Length + " / 4";
        }
        void Fit()
        {
            var area = ((RectTransform)listRoot.transform).rect.size;
            float scale = Mathf.Min(1, area.x * .34f / layout.sizeDelta.x, area.y * .94f / layout.sizeDelta.y);
            layout.localScale = Vector3.one * scale;
            if (deleteLayout)
                deleteLayout.localScale = Vector3.one * Mathf.Min(1, area.x * .9f / deleteLayout.sizeDelta.x, area.y * .9f / deleteLayout.sizeDelta.y);
            FramePreview();
        }
        void BeginPreview()
        {
            if (previewFramed || !previewCamera || !previewModel) return;
            originalCameraPosition = previewCamera.transform.position;
            originalCameraFov = previewCamera.fieldOfView;
            previewFramed = true;
        }
        void FramePreview()
        {
            if (!previewFramed) return;
            // 목록이 차지하는 오른쪽 공간을 피해 선택 캐릭터를 왼쪽에 크게 비춥니다.
            var cam = previewCamera.transform;
            var focus = previewModel.transform.TransformPoint(new Vector3(0, .76f, 0));
            float depth = Vector3.Dot(focus - originalCameraPosition, cam.forward);
            previewCamera.fieldOfView = previewFieldOfView;
            float halfHeight = depth * Mathf.Tan(previewFieldOfView * .5f * Mathf.Deg2Rad);
            cam.position = focus - cam.forward * depth
                + cam.right * ((1 - previewFocus.x * 2) * halfHeight * previewCamera.aspect)
                + cam.up * ((1 - previewFocus.y * 2) * halfHeight);
        }
        void EndPreview()
        {
            if (!previewFramed) return;
            if (previewCamera)
            {
                previewCamera.transform.position = originalCameraPosition;
                previewCamera.fieldOfView = originalCameraFov;
            }
            previewFramed = false;
        }
        void Update()
        {
            if (!opened) return;
            Fit();
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                escapeFrame = Time.frameCount;
                if (pendingDelete >= 0) CancelDelete(); else Close();
            }
        }
        void OnDestroy() { EndPreview(); if (active == this) active = null; }
    }
}
