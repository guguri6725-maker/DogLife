using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DogLife
{
    // 창, 입력칸, 버튼 이벤트는 Hierarchy/Inspector에서 연결합니다.
    [DefaultExecutionOrder(-300), DisallowMultipleComponent]
    public sealed class ValleyCustomLobbyWindow : MonoBehaviour
    {
        [SerializeField] CanvasGroup overlay;
        [SerializeField] RectTransform card;
        [SerializeField] GameObject[] pages;
        [SerializeField] ValleyLobbyButtonFeedback[] tabs;
        [SerializeField] CanvasGroup[] lobbyControls;
        [SerializeField] Text backLabel, actionLabel;
        [SerializeField] ValleyCustomRoomService service;
        [SerializeField] Button actionButton, previousButton, nextButton;
        [SerializeField] Button[] tabButtons;
        [SerializeField] InputField nameInput, passwordInput, codeInput, joinPasswordInput;
        [SerializeField] Text statusLabel, countLabel, roomNameLabel, roomCodeLabel, membersLabel;
        [SerializeField] GameObject[] emptyContent;
        [SerializeField] ValleyCustomRoomRow[] roomRows;
        [SerializeField, Min(.05f)] float transitionDuration = .2f;
        static ValleyCustomLobbyWindow instance;
        static int consumedEscapeFrame = -1;
        bool[] originalInteraction;
        bool opening, backgroundBlocked;
        float visibility;
        int page;
        int listPage;
        string selectedCode;

        public static bool IsOpen => instance && instance.overlay && instance.overlay.gameObject.activeInHierarchy;
        public static bool BlocksSettingsShortcut => IsOpen || consumedEscapeFrame == Time.frameCount;

        void Awake()
        {
            instance = this;
            originalInteraction = new bool[lobbyControls.Length];
            for (int i = 0; i < lobbyControls.Length; i++)
                if (lobbyControls[i]) originalInteraction[i] = lobbyControls[i].interactable;
        }

        void OnEnable() { if (service) service.Changed += RefreshView; }

        public void Open()
        {
            if (!overlay || ValleyShopWindow.BlocksSettingsShortcut || GameSettingsWindow.IsOpen || ValleyCharacterCreator.BlocksSettingsShortcut) return;
            opening = true;
            overlay.gameObject.SetActive(true);
            overlay.blocksRaycasts = true;
            overlay.interactable = true;
            if (EventSystem.current) EventSystem.current.SetSelectedGameObject(null);
            ShowPage(service && service.InRoom ? 3 : 0);
            SetBackgroundBlocked(true);
            if (service && !service.InRoom) service.RefreshRooms();
        }

        public void Close()
        {
            opening = false;
            if (overlay) overlay.interactable = false;
            if (EventSystem.current) EventSystem.current.SetSelectedGameObject(null);
            if (service) service.CloseBrowser();
        }

        public void Back()
        {
            if (service && (service.InRoom || service.Busy)) { service.LeaveRoom(); return; }
            if (page == 0) Close(); else ShowRoomList();
        }

        public void ShowRoomList() { if (CanChangePage()) { ShowPage(0); service?.RefreshRooms(); } }
        public void ShowCreateRoom() { if (CanChangePage()) ShowPage(1); }
        public void ShowJoinCode() { if (CanChangePage()) ShowPage(2); }
        bool CanChangePage() => !service || (!service.Busy && !service.InRoom);

        public void PreviousRooms() { listPage = Mathf.Max(0, listPage - 1); RefreshView(); }
        public void NextRooms() { listPage++; RefreshView(); }
        public void SelectRoom(string code) { selectedCode = code; RefreshView(); }

        public void CopyCode() { if(service && service.InRoom) GUIUtility.systemCopyBuffer=service.RoomCode; }

        public void Submit()
        {
            if (!service || service.Busy) return;
            if (service.InRoom)
            {
                if(service is ValleyFusionRoomService fusion && fusion.IsHost)fusion.StartMatch();
                return;
            }
            if (page == 1) service.CreateRoom(nameInput.text, passwordInput.text);
            else if (page == 2) service.JoinRoom(codeInput.text, joinPasswordInput.text);
            else
            {
                ValleyCustomRoomService.Room selected = null;
                foreach (var room in service.Rooms) if (room.Code == selectedCode) selected = room;
                if (selected == null) { service.RefreshRooms(); return; }
                if (selected.Password)
                {
                    codeInput.text = selected.Code;
                    joinPasswordInput.text = "";
                    ShowPage(2);
                    joinPasswordInput.Select();
                }
                else service.JoinRoom(selected.Code, "");
            }
        }

        void ShowPage(int index)
        {
            page = index;
            for (int i = 0; i < pages.Length; i++) if (pages[i]) pages[i].SetActive(i == index);
            for (int i = 0; i < tabs.Length; i++) if (tabs[i]) tabs[i].SetEmphasis(i == index);
            RefreshView();
        }

        void RefreshView()
        {
            bool inRoom = service && service.InRoom;
            bool busy = service && service.Busy;
            if (inRoom && page != 3) { ShowPage(3); return; }
            if (!inRoom && page == 3) { ShowPage(0); return; }
            if (statusLabel) statusLabel.text = service ? service.Status : "서버 연결 설정이 필요해요.";
            if (backLabel) backLabel.text = busy ? "취소" : inRoom ? "방 나가기" : page == 0 ? "돌아가기" : "목록으로";
            foreach (var tab in tabButtons) if (tab) tab.interactable = !busy && !inRoom;
            foreach (var input in new[] { nameInput, passwordInput, codeInput, joinPasswordInput }) if (input) input.interactable = !busy;
            if (actionButton) actionButton.interactable = service && !busy && (!inRoom || (service is ValleyFusionRoomService owner && owner.IsHost));
            int total = service ? service.Rooms.Count : 0;
            int pageSize = Mathf.Max(1, roomRows.Length);
            int pageCount = Mathf.Max(1, Mathf.CeilToInt((float)total / pageSize));
            listPage = Mathf.Clamp(listPage, 0, pageCount - 1);
            bool stillListed = false;
            if (service) foreach (var room in service.Rooms) if (room.Code == selectedCode && room.Open && room.Players < room.Capacity) stillListed = true;
            if (!stillListed) selectedCode = null;
            if (actionLabel) actionLabel.text = inRoom ? (service is ValleyFusionRoomService host && host.IsHost ? "전투 시작" : "방장 시작 대기") : page == 1 ? "방 만들기" : page == 0 && string.IsNullOrEmpty(selectedCode) ? "새로고침" : "참가";
            for (int i = 0; i < roomRows.Length; i++)
            {
                int index = listPage * pageSize + i;
                var room = service && index < total ? service.Rooms[index] : null;
                if (roomRows[i]) roomRows[i].Bind(room, room != null && room.Code == selectedCode, busy);
            }
            foreach (var content in emptyContent) if (content) content.SetActive(total == 0);
            if (countLabel) countLabel.text = "방 " + total + "개   ·   " + (listPage + 1) + " / " + pageCount;
            if (previousButton) previousButton.interactable = !busy && listPage > 0;
            if (nextButton) nextButton.interactable = !busy && listPage + 1 < pageCount;
            if (inRoom)
            {
                roomNameLabel.text = service.RoomName;
                roomCodeLabel.text = "초대 코드   " + service.RoomCode;
                membersLabel.text = service.Members;
                passwordInput.text = joinPasswordInput.text = "";
            }
        }

        void Update()
        {
            if (!overlay || !overlay.gameObject.activeSelf) return;
            // Esc는 하위 화면 → 방 목록 → 로비 순으로 돌아가며 설정창과 동시에 열리지 않습니다.
            if (opening && Input.GetKeyDown(KeyCode.Escape))
            {
                consumedEscapeFrame = Time.frameCount;
                Back();
            }
            visibility = Mathf.MoveTowards(visibility, opening ? 1 : 0, Time.unscaledDeltaTime / transitionDuration);
            float eased = 1 - Mathf.Pow(1 - visibility, 3);
            overlay.alpha = eased;
            if (card) card.localScale = Vector3.one * Mathf.Lerp(.975f, 1, eased);
            if (!opening && visibility <= 0)
            {
                overlay.gameObject.SetActive(false);
                SetBackgroundBlocked(false);
            }
        }

        void SetBackgroundBlocked(bool blocked)
        {
            if (backgroundBlocked == blocked) return;
            backgroundBlocked = blocked;
            for (int i = 0; i < lobbyControls.Length; i++)
                if (lobbyControls[i]) lobbyControls[i].interactable = blocked ? false : originalInteraction[i];
        }

        void OnDisable()
        {
            if (service) service.Changed -= RefreshView;
            opening = false;
            visibility = 0;
            if (overlay) overlay.gameObject.SetActive(false);
            if (originalInteraction != null) SetBackgroundBlocked(false);
        }

        void OnDestroy() { if (instance == this) instance = null; }
    }
}
