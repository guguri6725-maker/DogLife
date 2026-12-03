using UnityEngine;

namespace DogLife
{
    // 네트워크 전투의 권한 검사만 공유하며 오프라인 계절 게임은 그대로 둡니다.
    public static class ValleyNetworkRules
    {
        public static bool Active => ValleyFusionRoomService.Instance && ValleyFusionRoomService.Instance.MatchStarted;
        public static bool Server => Active && ValleyFusionRoomService.Instance.IsHost;
        public static ValleyNetworkActor Actor(Component component) => component ? component.GetComponentInParent<ValleyNetworkActor>() : null;
        public static bool Local(Component component) { var actor = Actor(component); return !Active || !actor || actor.IsLocal; }
        public static bool CanDamage => !Active || Server;
        public static bool CanHit(CombatHealth target, Component attacker)
        {
            if (!target || (attacker && target.transform == attacker.transform)) return false;
            var targetActor = Actor(target);
            if (Active && targetActor && (!targetActor.Ready || targetActor.ReturningToLobby)) return false;
            return !target.player || (Active && Actor(target) && Actor(attacker) && Actor(target) != Actor(attacker));
        }
    }
}
