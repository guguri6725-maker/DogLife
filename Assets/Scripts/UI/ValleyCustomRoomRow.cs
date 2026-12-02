using UnityEngine;
using UnityEngine.UI;

namespace DogLife
{
    // 목록의 행은 Hierarchy에 미리 만들고, 서버에서 받은 내용만 채웁니다.
    public sealed class ValleyCustomRoomRow : MonoBehaviour
    {
        [SerializeField] ValleyCustomLobbyWindow window;
        [SerializeField] Button button;
        [SerializeField] Text roomName, map, players, status;
        [SerializeField] ValleyLobbyButtonFeedback feedback;
        string code;

        public void Bind(ValleyCustomRoomService.Room room, bool selected, bool busy)
        {
            gameObject.SetActive(room != null);
            if (room == null) { code = null; return; }
            code = room.Code;
            roomName.text = room.Name;
            map.text = "봄의 계곡";
            players.text = room.Players + " / " + room.Capacity;
            status.text = !room.Open ? "진행 중" : room.Players >= room.Capacity ? "가득 참" : room.Password ? "비밀번호" : "대기 중";
            button.interactable = !busy && room.Open && room.Players < room.Capacity;
            feedback.SetEmphasis(selected);
        }

        public void Select() { if (window && !string.IsNullOrEmpty(code)) window.SelectRoom(code); }
    }
}
