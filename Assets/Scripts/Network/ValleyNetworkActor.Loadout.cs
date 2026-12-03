using Fusion;
using UnityEngine;

namespace DogLife
{
    public sealed partial class ValleyNetworkActor
    {
        [Networked] public NetworkBool LoadoutReady { get; set; }
        [Networked] public NetworkBool ReturningToLobby { get; set; }
        bool loadoutInputEnabled;
        string sealedReturnBag;

        public bool AcceptInitialLoadout(string json)
        {
            if (!HasStateAuthority || LoadoutReady || ReturningToLobby || !bag.TryValidateLoadout(json, out _)) return false;
            Applying = true;
            try { bag.ApplyNetworkSnapshot(json); LoadoutReady = true; PublishBag(); }
            finally { Applying = false; }
            return true;
        }
        // 복귀 내용을 먼저 확정하고 서버의 남은 아이템을 비워 복귀 후 시체에서 재복제되지 않게 합니다.
        public string SealReturnLoadout()
        {
            if (!HasStateAuthority || !LoadoutReady) return null;
            if (sealedReturnBag != null) return sealedReturnBag;
            ReturningToLobby = true;
            combat.Cancel(); potion.Deselect(); motor.readInput = false; bag.weapons.readInput = false;
            motor.StopForAttack();
            sealedReturnBag = bag.CaptureNetworkSnapshot();
            Applying = true;
            try { bag.ApplyNetworkSnapshot(ValleyInventory.EmptyLoadout()); corpse.RefreshNetworkContents(); PublishBag(); }
            finally { Applying = false; }
            return sealedReturnBag;
        }
        void UpdateLoadoutInput()
        {
            if (!IsLocal) return;
            bool ready = LoadoutReady && !ReturningToLobby && (HasStateAuthority || appliedRevision >= 0);
            if (ready && !loadoutInputEnabled && !Health.Dead)
            {
                loadoutInputEnabled = true;
                motor.readInput = true; bag.weapons.readInput = !ValleyInventory.IsOpen;
            }
            else if (!ready)
            {
                motor.readInput = false; bag.weapons.readInput = false;
            }
        }
    }
}
