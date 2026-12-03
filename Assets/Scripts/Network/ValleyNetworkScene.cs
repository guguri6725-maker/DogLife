using System.Collections.Generic;
using Fusion;
using UnityEngine;

namespace DogLife
{
    // 씬과 플레이어 프리팹은 Hierarchy에서 제작하며 이 컴포넌트는 접속자별 생성만 담당합니다.
    public sealed class ValleyNetworkScene : MonoBehaviour
    {
        public static ValleyNetworkScene Instance { get; private set; }
        public NetworkObject playerPrefab;
        public GameObject offlineRig;
        public ValleyCorpseWindow corpseWindowTemplate;
        public GameObject[] practiceDummies;
        public ForestGuardianEncounter boss;
        public Transform spawnPoint;
        public Vector3 SpawnPosition => spawnPoint.position;
        public Vector3 SpawnRight => spawnPoint.right;
        readonly Dictionary<PlayerRef, NetworkObject> spawned = new Dictionary<PlayerRef, NetworkObject>();
        void Awake()
        {
            Instance = this;
            if (!ValleyNetworkRules.Active) return;
            offlineRig.SetActive(false);
            foreach (var dummy in practiceDummies) if (dummy) dummy.SetActive(false);
            CombatFeedback.CancelGlobalHitSlow(); Time.timeScale = 1; Time.fixedDeltaTime = .02f;
        }
        public void SpawnPlayers(NetworkRunner runner)
        {
            if (!runner.IsServer) return;
            foreach (var player in runner.ActivePlayers)
                if (!spawned.ContainsKey(player))
                {
                    var obj = runner.Spawn(playerPrefab, Vector3.zero, Quaternion.identity, player, (r,o)=>o.GetComponent<ValleyNetworkActor>().Position=SpawnPosition+SpawnRight*(Mathf.Max(0,player.PlayerId-1)%4*2.5f));
                    spawned.Add(player, obj); runner.SetPlayerObject(player, obj);
                }
        }
        public void RemovePlayer(NetworkRunner runner, PlayerRef player)
        {
            if (!runner.IsServer || !spawned.TryGetValue(player, out var obj)) return;
            spawned.Remove(player);
            if (!obj) return;
            var actor = obj.GetComponent<ValleyNetworkActor>();
            // 연결이 갑자기 끝나도 복귀한 소지품이 남은 시체에 중복되지 않게 정리합니다.
            if (actor && actor.Ready) actor.SealReturnLoadout();
            if (actor && actor.Health.Dead) obj.RemoveInputAuthority();
            else runner.Despawn(obj);
        }
        void OnDestroy() { if (Instance == this) Instance = null; }
    }
}
