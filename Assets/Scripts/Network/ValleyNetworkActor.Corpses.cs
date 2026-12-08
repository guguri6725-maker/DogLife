using Fusion;
using UnityEngine;

namespace DogLife
{
    public sealed partial class ValleyNetworkActor
    {
        SoloPlayerCorpse corpse;
        ValleyItemPickup pickup;
        ValleyNetworkActor searchTarget;
        float searchReadyAt;

        public void StartCorpseSearch(SoloPlayerCorpse target)
        {
            if (IsLocal && target && target.Actor && target.Actor.Ready)
                RPC_SearchCorpse(target.Actor.Object.Id);
        }

        public void EndCorpseSearch()
        {
            if (IsLocal) RPC_SearchCorpse(default);
        }

        public void RequestCorpseItem(SoloPlayerCorpse target, string id, Vector2Int? cell)
        {
            if (!IsLocal || !target || !target.Actor || !target.Actor.Ready) return;
            RPC_LootCorpse(target.Actor.Object.Id, id, cell.HasValue, cell.GetValueOrDefault());
        }

        bool CanInspect(ValleyNetworkActor target)
        {
            return Ready && !AxeHookBlocksAction && !ReturningToLobby && !Health.Dead && target && target != this && target.Ready && !target.ReturningToLobby && target.Health.Dead
                && pickup.CanReachCorpse(target.corpse, false);
        }

        [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
        void RPC_SearchCorpse(NetworkId targetId)
        {
            searchTarget = null;
            if (!targetId.IsValid || !Runner.TryFindObject(targetId, out var obj)) return;
            var target = obj.GetComponent<ValleyNetworkActor>();
            if (!CanInspect(target)) return;
            searchTarget = target;
            searchReadyAt = Time.unscaledTime + Mathf.Max(.1f, pickup.corpseSearchDuration);
        }

        [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
        void RPC_LootCorpse(NetworkId targetId, string itemId, NetworkBool place, Vector2Int cell)
        {
            if (!searchTarget || searchTarget.Object.Id != targetId || !CanInspect(searchTarget)
                || Time.unscaledTime < searchReadyAt || string.IsNullOrEmpty(itemId) || itemId.Length > 64) return;
            if (place && (cell.x < 0 || cell.y < 0 || cell.x >= bag.columns || cell.y >= bag.rows)) return;
            var source = searchTarget.corpse;
            if (!source.Transfer(source.FindEntry(itemId), bag, place ? cell : (Vector2Int?)null, false)) return;
            searchTarget.PublishBag();
            PublishBag();
        }
    }
}
