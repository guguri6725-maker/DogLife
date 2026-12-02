using UnityEngine;

namespace DogLife
{
    // 피해는 재계산하지 않고 확정된 명중의 시각 효과만 다른 화면에서 재생합니다.
    public static class ValleyNetworkImpact
    {
        public static void Replay(Vector3 point, Vector3 direction, float power, Color tint, int attacker, CombatHealth victim, float damage, bool emphasized, int group, bool cameraFeedback)
        {
            CombatContactVfx.Spawn(point, direction, tint, power, valley: true);
            var local = ValleyNetworkActor.Local;
            if (local && local.Object.InputAuthority.PlayerId == attacker)
            {
                if (victim && victim.player)
                    DamageNumber.Show(victim, damage, point, emphasized, group, playerHit: true);
                if (cameraFeedback) local.view.WeaponContact(local.motor.transform, power);
                local.motor.GetComponent<CombatFeedback>().ReplayNetworkContact(point, direction);
            }
        }
    }
}
