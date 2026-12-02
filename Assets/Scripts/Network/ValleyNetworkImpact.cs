using UnityEngine;

namespace DogLife
{
    // 피해는 재계산하지 않고 확정된 명중의 시각 효과만 다른 화면에서 재생합니다.
    public static class ValleyNetworkImpact
    {
        public static void Replay(Vector3 point, Vector3 direction, float power, Color tint, int attacker)
        {
            CombatContactVfx.Spawn(point, direction, tint, power, 1);
            var local = ValleyNetworkActor.Local;
            if (local && local.Object.InputAuthority.PlayerId == attacker)
            {
                local.view.WeaponContact(local.motor.transform, power);
                local.motor.GetComponent<CombatFeedback>().ReplayNetworkContact(point, direction);
            }
        }
    }
}
