using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Fusion;
using Fusion.Sockets;
using UnityEngine;

namespace DogLife
{
    // Runner 프리팹과 Photon 설정은 Inspector에서 연결합니다. 게임 전투 동기화와는 독립된 방 연결입니다.
    [DisallowMultipleComponent]
    public sealed partial class ValleyFusionRoomService : ValleyCustomRoomService, INetworkRunnerCallbacks
    {
        [SerializeField] NetworkRunner runnerPrefab;
        [SerializeField] string lobbyName = "fightworld-custom-v1";
        [SerializeField, Range(2, 4)] int maxPlayers = 4;
        [SerializeField, Min(10)] int timeoutSeconds = 30;
        public static ValleyFusionRoomService Instance { get; private set; }
        public bool MatchStarted { get; private set; }
        public bool IsHost => runner && runner.IsRunning && runner.IsServer;
        public NetworkRunner Runner => runner;
        public const string LobbyScene = "Assets/Scenes/SpringValley/ValleyLobby.unity";
        public const string MatchScene = "Assets/Scenes/SpringValley/SpringValley.unity";
        internal static bool IsValleyScene(string path) => path == LobbyScene || path == MatchScene;
        void Awake() { Instance=this; DontDestroyOnLoad(gameObject); }
        public void StartMatch()
        {
            if(!InRoom || Busy || !IsHost || MatchStarted)return;
            int index=UnityEngine.SceneManagement.SceneUtility.GetBuildIndexByScenePath(MatchScene);
            if(index<0){Status="전투 씬의 Build Settings 연결이 필요해요.";Notify();return;}
            Run(async token=>{
                MatchStarted=true;runner.SessionInfo.IsOpen=false;runner.SessionInfo.IsVisible=false;
                var load=runner.LoadScene(SceneRef.FromPath(MatchScene),UnityEngine.SceneManagement.LoadSceneMode.Single);
                while(!load.IsDone){token.ThrowIfCancellationRequested();await Task.Yield();}
            },"전투에 입장하는 중…");
        }
        async Task ReturnToLobby()
        {
            ValleyLoadoutSession.Commit();
            Instance=null; Time.timeScale=1;Time.fixedDeltaTime=.02f;
            Cursor.lockState=CursorLockMode.None;Cursor.visible=true;
            var load=UnityEngine.SceneManagement.SceneManager.LoadSceneAsync(LobbyScene);
            while(!load.isDone)await Task.Yield();
            if(this)Destroy(gameObject);
        }
        const string Prefix = "FW1-";
        NetworkRunner runner;
        CancellationTokenSource operation;
        byte[] expectedToken;
        bool lobbyReady, userCancelled, tearingDown;
        float nextMemberRefresh;

        public override void RefreshRooms()
        {
            if (Busy || InRoom) return;
            if (runner && lobbyReady) { Status = "방 목록이 실시간으로 갱신되고 있어요."; Notify(); return; }
            Run(async token =>
            {
                await FreshRunner(token);
                var result = await runner.JoinSessionLobby(SessionLobby.Custom, lobbyName, cancellationToken: token);
                token.ThrowIfCancellationRequested();
                if (!result.Ok) throw new RoomConnectionException(result.ShutdownReason.ToString());
                lobbyReady = true;
                Status = "참가할 방을 선택하거나 새 방을 만들어 주세요.";
            }, "방 목록에 연결하는 중…");
        }

        public override void CreateRoom(string roomName, string password)
        {
            if (Busy || InRoom) return;
            string title = CleanName(roomName);
            if (string.IsNullOrWhiteSpace(title)) { Status = "방 이름을 입력해 주세요."; Notify(); return; }
            if ((password ?? "").Length > 32) { Status = "비밀번호는 32자 이하로 입력해 주세요."; Notify(); return; }
            Run(async token =>
            {
                await FreshRunner(token);
                string code = Guid.NewGuid().ToString("N").Substring(0, 8).ToUpperInvariant();
                expectedToken = MakeToken(code, password);
                var args = Arguments(code, GameMode.Host, token);
                args.PlayerCount = maxPlayers;
                args.IsVisible = true;
                args.IsOpen = true;
                // 비밀번호나 검증 해시는 공개 방 속성에 넣지 않습니다.
                args.SessionProperties = new Dictionary<string, SessionProperty>
                {
                    { "title", title }, { "map", "spring-valley" }, { "pw", string.IsNullOrEmpty(password) ? 0 : 1 }
                };
                var result = await runner.StartGame(args);
                token.ThrowIfCancellationRequested();
                if (!result.Ok) throw new RoomConnectionException(result.ShutdownReason.ToString());
                EnteredRoom(code, title);
            }, "방을 만드는 중…");
        }

        public override void JoinRoom(string code, string password)
        {
            if (Busy || InRoom) return;
            code = NormalizeCode(code);
            if (code.Length != 8 || code.Any(c => !Uri.IsHexDigit(c)))
            { Status = "8자리 초대 코드를 확인해 주세요."; Notify(); return; }
            if ((password ?? "").Length > 32) { Status = "비밀번호는 32자 이하로 입력해 주세요."; Notify(); return; }
            string targetCode = code;
            Run(async token =>
            {
                await FreshRunner(token);
                var args = Arguments(targetCode, GameMode.Client, token);
                // 잘못된 초대 코드로 빈 방이 자동 생성되는 것을 막습니다.
                args.EnableClientSessionCreation = false;
                args.ConnectionToken = MakeToken(targetCode, password);
                var result = await runner.StartGame(args);
                token.ThrowIfCancellationRequested();
                if (!result.Ok) throw new RoomConnectionException(result.ShutdownReason.ToString());
                EnteredRoom(targetCode, Property(runner.SessionInfo, "title", "CUSTOM"));
            }, "방에 참가하는 중…");
        }

        StartGameArgs Arguments(string code, GameMode mode, CancellationToken token) => new StartGameArgs
        {
            GameMode = mode,
            SessionName = Prefix + code,
            CustomLobbyName = lobbyName,
            StartGameCancellationToken = token,
            SceneManager = runner.GetComponent<NetworkSceneManagerDefault>(),
            ObjectProvider = runner.GetComponent<NetworkObjectProviderDefault>()
        };

        async Task FreshRunner(CancellationToken token)
        {
            await StopRunner();
            token.ThrowIfCancellationRequested();
            if (!runnerPrefab) throw new InvalidOperationException("Missing runner prefab");
            // Fusion Runner는 종료 후 재사용할 수 없어 미리 제작한 프리팹을 새로 사용합니다.
            runner = Instantiate(runnerPrefab);
            runner.name = "Valley Custom Network Runner";
            runner.ProvideInput = false;
            runner.AddCallbacks(this);
        }

        void EnteredRoom(string code, string title)
        {
            InRoom = true;
            RoomCode = code;
            RoomName = CleanName(title);
            rooms.Clear();
            Status = "방에 연결됐어요.";
            RefreshMembers();
        }

        async void Run(Func<CancellationToken, Task> action, string message)
        {
            if (Busy || tearingDown) return;
            Busy = true;
            userCancelled = false;
            Status = message;
            operation = new CancellationTokenSource(TimeSpan.FromSeconds(timeoutSeconds));
            Notify();
            try { await action(operation.Token); }
            catch (OperationCanceledException)
            {
                bool wasMatch = MatchStarted;
                await StopRunner();
                if (wasMatch && this && !tearingDown) await ReturnToLobby();
                Status = userCancelled ? "연결을 취소했어요." : "연결 시간이 초과됐어요. 다시 시도해 주세요.";
            }
            catch (Exception ex)
            {
                bool wasMatch = MatchStarted;
                await StopRunner();
                if (wasMatch && this && !tearingDown) await ReturnToLobby();
                Status = ex is RoomConnectionException ? ErrorMessage(ex.Message) : "연결하지 못했어요. 설정과 인터넷 연결을 확인해 주세요.";
                // App ID, 방 비밀번호, 인증 토큰을 로그에 남기지 않습니다.
                Debug.LogWarning("[Valley Custom] Connection failed: " + ex.GetType().Name);
            }
            finally
            {
                operation?.Dispose();
                operation = null;
                Busy = false;
                if (this && !tearingDown) Notify();
            }
        }

        public override void LeaveRoom()
        {
            if (Busy)
            {
                // 최종 소지품을 받고 있는 도중의 중복 클릭은 저장을 중단하지 않습니다.
                if (MatchStarted) return;
                userCancelled = true; operation?.Cancel(); return;
            }
            Run(async token => {
                bool wasMatch = MatchStarted;
                if (wasMatch && !await FinalizeMatchInventories(token)) return;
                await StopRunner();
                if (wasMatch) { await ReturnToLobby(); return; }
                Status = "방에서 나왔어요. 새로고침으로 목록을 확인해 주세요.";
            }, "소지품을 저장하고 연결을 종료하는 중…");
        }

        public override void CloseBrowser()
        {
            // 접속한 방은 창을 닫아도 유지하고, 단순 목록 조회 연결은 정리합니다.
            if (!InRoom) LeaveRoom();
        }

        async Task StopRunner()
        {
            var old = runner;
            if (MatchStarted) ValleyLoadoutSession.Commit();
            ResetLoadoutTransfer();
            runner = null;
            InRoom = lobbyReady = false;
            expectedToken = null;
            RoomName = RoomCode = Members = "";
            rooms.Clear();
            if (!old) { MatchStarted = false; return; }
            old.RemoveCallbacks(this);
            try { await old.Shutdown(); }
            catch (Exception ex) { Debug.LogWarning("[Valley Custom] Shutdown: " + ex.GetType().Name); }
            finally { if (old) Destroy(old.gameObject); MatchStarted=false; }
        }

        void Update()
        {
            TickPendingLoadouts();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            TickProbe();
#endif
            if (!InRoom || !runner || Time.unscaledTime < nextMemberRefresh) return;
            nextMemberRefresh = Time.unscaledTime + .3f;
            RefreshMembers();
        }

        void RefreshMembers()
        {
            if (!runner || !runner.IsRunning) return;
            var active = runner.ActivePlayers.OrderBy(p => p.PlayerId).ToArray();
            string members = "참가 인원   " + active.Length + " / " + runner.SessionInfo.MaxPlayers + "\n";
            members += string.Join("\n", active.Select(p => "플레이어 " + p.PlayerId + (p == runner.LocalPlayer ? runner.IsServer ? "  ·  방장 / 나" : "  ·  나" : "")));
            if (Members == members) return;
            Members = members;
            Notify();
        }

        public void OnSessionListUpdated(NetworkRunner source, List<SessionInfo> sessions)
        {
            if (source != runner || InRoom) return;
            rooms.Clear();
            foreach (var session in sessions)
            {
                if (!session.IsVisible || !session.Name.StartsWith(Prefix, StringComparison.Ordinal) || Property(session, "map", "") != "spring-valley") continue;
                string code = session.Name.Substring(Prefix.Length);
                if (code.Length != 8 || code.Any(c => !Uri.IsHexDigit(c))) continue;
                rooms.Add(new Room { Code = code, Name = CleanName(Property(session, "title", "CUSTOM")), Players = session.PlayerCount,
                    Capacity = session.MaxPlayers, Open = session.IsOpen, Password = Property(session, "pw", "0") == "1" });
            }
            rooms.Sort((a, b) => string.CompareOrdinal(a.Name + a.Code, b.Name + b.Code));
            Notify();
        }

        public void OnConnectRequest(NetworkRunner source, NetworkRunnerCallbackArgs.ConnectRequest request, byte[] token)
        {
            bool valid = source == runner && expectedToken != null && token != null && token.Length == expectedToken.Length;
            int difference = 0;
            if (valid) for (int i = 0; i < token.Length; i++) difference |= token[i] ^ expectedToken[i];
            if (valid && difference == 0 && !MatchStarted && source.ActivePlayers.Count() < maxPlayers) request.Accept();
            else request.Refuse();
        }

        public void OnShutdown(NetworkRunner source, ShutdownReason reason)
        {
            if (source != runner || Busy || tearingDown) return;
            Run(async token =>
            {
                // Fusion의 종료 콜백 순회가 끝난 뒤 Runner를 정리합니다.
                await Task.Yield();
                bool wasMatch=MatchStarted; await StopRunner();
                if(wasMatch){await ReturnToLobby();return;}
                Status = ErrorMessage(reason.ToString());
            }, "연결이 종료됐어요.");
        }

        async void OnDisable()
        {
            tearingDown = true;
            operation?.Cancel();
            await StopRunner();
        }
        void OnEnable() { tearingDown = false; }

        static byte[] MakeToken(string code, string password)
        {
            using (var hash = SHA256.Create()) return hash.ComputeHash(Encoding.UTF8.GetBytes("fightworld-custom-v1\n" + code + "\n" + (password ?? "")));
        }
        static string NormalizeCode(string code) => (code ?? "").Trim().ToUpperInvariant().Replace(Prefix, "").Replace(" ", "");
        static string CleanName(string value) => new string((value ?? "").Where(c => !char.IsControl(c)).Take(24).ToArray()).Trim();
        static string Property(SessionInfo info, string key, string fallback) => info.Properties != null && info.Properties.TryGetValue(key, out var value) ? Convert.ToString(value.PropertyValue) : fallback;
        sealed class RoomConnectionException : Exception { public RoomConnectionException(string reason) : base(reason) { } }

        static string ErrorMessage(string reason)
        {
            if (reason == "GameNotFound") return "방을 찾을 수 없어요. 초대 코드와 방 상태를 확인해 주세요.";
            if (reason == "GameIsFull") return "방의 참가 인원이 가득 찼어요.";
            if (reason == "GameClosed") return "이미 닫힌 방이에요.";
            if (reason == "ConnectionRefused") return "참가가 거절됐어요. 비밀번호와 남은 자리를 확인해 주세요.";
            if (reason.Contains("Authentication") || reason.Contains("AppId")) return "Photon 인증에 실패했어요. Fusion App ID 설정을 확인해 주세요.";
            if (reason.Contains("MaxCcu")) return "현재 테스트 서버의 동시 접속 한도에 도달했어요.";
            if (reason == "DisconnectedByPluginLogic" || reason == "ConnectionTimeout") return "방장 또는 서버와 연결이 끊겼어요.";
            return "방 연결이 종료됐어요. 새로고침 후 다시 참가해 주세요.";
        }

        public void OnPlayerJoined(NetworkRunner r, PlayerRef p) { if (r == runner) nextMemberRefresh = 0; }
        public void OnPlayerLeft(NetworkRunner r, PlayerRef p) { if (r == runner) { nextMemberRefresh = 0; if(ValleyNetworkScene.Instance)ValleyNetworkScene.Instance.RemovePlayer(r,p); } }
        public void OnConnectedToServer(NetworkRunner r) { }
        public void OnDisconnectedFromServer(NetworkRunner r, NetDisconnectReason reason) { }
        public void OnConnectFailed(NetworkRunner r, NetAddress address, NetConnectFailedReason reason) { }
        public void OnInput(NetworkRunner r, NetworkInput input) { }
        public void OnInputMissing(NetworkRunner r, PlayerRef p, NetworkInput input) { }
        public void OnUserSimulationMessage(NetworkRunner r, SimulationMessagePtr message) { }
        public void OnCustomAuthenticationResponse(NetworkRunner r, Dictionary<string, object> data) { }
        public void OnHostMigration(NetworkRunner r, HostMigrationToken token) { if (r == runner) LeaveRoom(); }
        public void OnReliableDataReceived(NetworkRunner r, PlayerRef p, ReliableKey key, ReadOnlySpan<byte> data) { ReceiveLoadout(r, p, key, data); }
        public void OnReliableDataProgress(NetworkRunner r, PlayerRef p, ReliableKey key, float progress) { }
        public void OnSceneLoadDone(NetworkRunner r) { if(r==runner && ValleyNetworkScene.Instance)ValleyNetworkScene.Instance.SpawnPlayers(r); }
        public void OnSceneLoadStart(NetworkRunner r) { if(r==runner)MatchStarted=true; }
        public void OnObjectEnterAOI(NetworkRunner r, NetworkObject obj, PlayerRef p) { }
        public void OnObjectExitAOI(NetworkRunner r, NetworkObject obj, PlayerRef p) { }
    }
}
