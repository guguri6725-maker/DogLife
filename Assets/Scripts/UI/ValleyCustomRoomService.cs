using System;
using System.Collections.Generic;
using UnityEngine;

namespace DogLife
{
    // UI는 이 상태만 읽고, 실제 접속과 수명 관리는 Fusion 서비스가 담당합니다.
    public abstract class ValleyCustomRoomService : MonoBehaviour
    {
        public sealed class Room
        {
            public string Code, Name;
            public int Players, Capacity;
            public bool Open, Password;
        }

        public event Action Changed;
        protected readonly List<Room> rooms = new List<Room>();
        public IReadOnlyList<Room> Rooms => rooms;
        public bool Busy { get; protected set; }
        public bool InRoom { get; protected set; }
        public string Status { get; protected set; } = "";
        public string RoomName { get; protected set; } = "";
        public string RoomCode { get; protected set; } = "";
        public string Members { get; protected set; } = "";
        protected void Notify() => Changed?.Invoke();
        public abstract void RefreshRooms();
        public abstract void CreateRoom(string roomName, string password);
        public abstract void JoinRoom(string code, string password);
        public abstract void LeaveRoom();
        public abstract void CloseBrowser();
    }
}
