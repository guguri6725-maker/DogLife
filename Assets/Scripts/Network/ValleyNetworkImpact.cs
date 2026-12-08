using UnityEngine;

namespace DogLife
{
    // 피해는 재계산하지 않고 확정된 명중의 시각 효과만 다른 화면에서 재생합니다.
    public static class ValleyNetworkImpact
    {
        public static void Replay(Vector3 point, Vector3 direction, float power, Color tint, int attacker, CombatHealth victim, float damage, bool emphasized, int group, bool cameraFeedback,bool contactVfx=true,bool enhancedSword=false,bool axeImpact=false)
        {
            // 전용 폭발을 재생하는 명중에는 흰 검 타격 효과를 겹치지 않습니다.
            if (contactVfx && axeImpact)
            {
                foreach (var source in ValleyNetworkActor.Players)
                    if (source && source.Ready && source.Object.InputAuthority.PlayerId == attacker)
                    { ValleyAxeImpact.Contact(source.motor.GetComponent<BasicWeaponCombat>(), point, direction, power, enhancedSword); break; }
            }
            else if(contactVfx)CombatContactVfx.Spawn(point, direction, tint, power, valley: true, enhancedSword: enhancedSword);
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
