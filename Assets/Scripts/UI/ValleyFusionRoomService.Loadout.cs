using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Fusion;
using Fusion.Sockets;
using UnityEngine;

namespace DogLife
{
    public sealed partial class ValleyFusionRoomService
    {
        const int LoadoutProtocol = 0x564C4931;
        const int SubmitLoadout = 1, ReturnRequest = 2, FinalLoadout = 3, FinalAck = 4;
        sealed class Submission { public int nonce; public string json; public bool attempted; }
        readonly Dictionary<PlayerRef, Submission> submissions = new Dictionary<PlayerRef, Submission>();
        readonly HashSet<PlayerRef> returnAcks = new HashSet<PlayerRef>();
        int localLoadoutNonce;
        bool finalLoadoutReceived;

        public void BeginLocalLoadout(ValleyNetworkActor actor)
        {
            localLoadoutNonce = Guid.NewGuid().GetHashCode();
            finalLoadoutReceived = false;
            string saved = ValleyLoadoutSession.Begin();
            string json = string.IsNullOrEmpty(saved) ? actor.bag.CaptureNetworkSnapshot() : saved;
            if (!actor.bag.TryValidateLoadout(json, out var error))
            { Status = error; Notify(); Debug.LogError("[Valley Loadout] " + error); return; }
            if (runner.IsServer)
            {
                submissions[runner.LocalPlayer] = new Submission { nonce = localLoadoutNonce, json = json, attempted = true };
                actor.AcceptInitialLoadout(json);
            }
            else runner.SendReliableDataToServer(LoadoutKey(SubmitLoadout, localLoadoutNonce), Encoding.UTF8.GetBytes(json));
        }
        static ReliableKey LoadoutKey(int kind, int nonce) => ReliableKey.FromInts(LoadoutProtocol, kind, nonce, 0);
        ValleyNetworkActor ActorFor(PlayerRef player)
        {
            var obj = runner ? runner.GetPlayerObject(player) : null;
            return obj ? obj.GetComponent<ValleyNetworkActor>() : null;
        }
        void ReceiveLoadout(NetworkRunner source, PlayerRef player, ReliableKey key, ReadOnlySpan<byte> bytes)
        {
            if (source != runner || !MatchStarted || bytes.Length > ValleyInventory.MaxLoadoutBytes) return;
            key.GetInts(out int protocol, out int kind, out int nonce, out _);
            if (protocol != LoadoutProtocol) return;
            if (source.IsServer)
            {
                if (kind == SubmitLoadout)
                {
                    // 송신자의 PlayerRef에만 적용합니다. 다른 플레이어의 저장 ID는 받지 않습니다.
                    if (!source.ActivePlayers.Contains(player) || submissions.ContainsKey(player)) return;
                    submissions[player] = new Submission { nonce = nonce, json = Encoding.UTF8.GetString(bytes) };
                    ApplySubmittedLoadout(player);
                }
                else if (submissions.TryGetValue(player, out var entry) && entry.nonce == nonce)
                {
                    if (kind == ReturnRequest) SendFinalLoadout(player);
                    else if (kind == FinalAck) returnAcks.Add(player);
                }
            }
            else if (kind == FinalLoadout && nonce == localLoadoutNonce)
            {
                var actor = ValleyNetworkActor.Local;
                string json = Encoding.UTF8.GetString(bytes);
                if (!actor || !actor.bag.TryValidateLoadout(json, out _)) return;
                // 로비 전환보다 먼저 저장하고 ACK를 보냅니다. 빈 최종 가방도 그대로 저장합니다.
                ValleyLoadoutSession.Commit(json);
                finalLoadoutReceived = true;
                source.SendReliableDataToServer(LoadoutKey(FinalAck, nonce), Array.Empty<byte>());
            }
        }
        void ApplySubmittedLoadout(PlayerRef player)
        {
            var actor = ActorFor(player);
            if (actor && !actor.LoadoutReady && submissions.TryGetValue(player, out var entry) && !entry.attempted)
            {
                // 잘못된 제출을 매 프레임 다시 적용하거나 경고하지 않습니다.
                entry.attempted = true;
                if (!actor.AcceptInitialLoadout(entry.json))
                    Debug.LogWarning("[Valley Loadout] Invalid departure inventory rejected.");
            }
        }
        void TickPendingLoadouts()
        {
            if (!runner || !runner.IsServer || !MatchStarted) return;
            foreach (var player in submissions.Keys) ApplySubmittedLoadout(player);
        }
        void SendFinalLoadout(PlayerRef player)
        {
            var actor = ActorFor(player);
            if (!actor || !submissions.TryGetValue(player, out var entry)) return;
            string json = actor.SealReturnLoadout();
            if (string.IsNullOrEmpty(json)) return;
            if (player == runner.LocalPlayer)
            { ValleyLoadoutSession.Commit(json); returnAcks.Add(player); finalLoadoutReceived = true; }
            else runner.SendReliableDataToPlayer(player, LoadoutKey(FinalLoadout, entry.nonce), Encoding.UTF8.GetBytes(json));
        }
        async Task<bool> FinalizeMatchInventories(CancellationToken token)
        {
            if (!runner || !runner.IsRunning) { ValleyLoadoutSession.Commit(); return true; }
            if (runner.IsServer)
            {
                var players = runner.ActivePlayers.ToArray();
                foreach (var player in players) SendFinalLoadout(player);
                float deadline = Time.realtimeSinceStartup + 4;
                while (runner && players.Any(p => !returnAcks.Contains(p) && runner.ActivePlayers.Contains(p)) && Time.realtimeSinceStartup < deadline)
                { token.ThrowIfCancellationRequested(); await Task.Yield(); }
                // 방장 종료 시 모든 참가자에게 먼저 최종 내용을 전송합니다.
                return true;
            }
            if (finalLoadoutReceived) return true;
            runner.SendReliableDataToServer(LoadoutKey(ReturnRequest, localLoadoutNonce), Array.Empty<byte>());
            float timeout = Time.realtimeSinceStartup + 6;
            while (!finalLoadoutReceived && runner && runner.IsRunning && Time.realtimeSinceStartup < timeout)
            { token.ThrowIfCancellationRequested(); await Task.Yield(); }
            if (finalLoadoutReceived) return true;
            if (!runner || !runner.IsRunning) { ValleyLoadoutSession.Commit(); return true; }
            Status = "소지품 저장 응답을 기다리고 있어요. 잠시 후 다시 나가 주세요."; Notify();
            return false;
        }
        void ResetLoadoutTransfer()
        { submissions.Clear(); returnAcks.Clear(); finalLoadoutReceived = false; localLoadoutNonce = 0; }
    }
}
