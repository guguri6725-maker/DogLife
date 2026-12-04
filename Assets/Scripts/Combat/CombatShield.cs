using UnityEngine;

namespace DogLife
{
    // Inspector에서 연결한 대상만 사용하는 임시 흡수 보호막입니다.
    [DisallowMultipleComponent]
    public sealed class CombatShield : MonoBehaviour
    {
        public CombatHealth health;
        float amount, expires;
        public float Amount => health && !health.Dead && Time.time < expires ? amount : 0;
        // HUD는 부여 당시의 보호막 체력을 기준으로 남은 흡수량을 표시합니다.
        public float Capacity { get; private set; }
        public float Remaining => Amount > 0 ? Mathf.Max(0, expires - Time.time) : 0;
        public float GrantedAt { get; private set; } = -100;
        public float HitAt { get; private set; } = -100;
        public Vector3 HitPosition { get; private set; }
        public float EndedAt { get; private set; } = -100;
        public bool WasBroken { get; private set; }
        public int GrantRevision { get; private set; }
        public int HitRevision { get; private set; }
        public int EndRevision { get; private set; }

        public void Grant(float capacity, float seconds)
        {
            if (!ValleyNetworkRules.CanDamage || !health || health.Dead || capacity <= 0 || seconds <= 0) return;
            Capacity = amount = capacity; expires = Time.time + seconds; GrantedAt = Time.time;
            WasBroken = false; EndedAt = -100;
            GrantRevision++;
        }
        public float Absorb(float damage, Vector3 contact)
        {
            float absorbed = Mathf.Min(Amount, Mathf.Max(0, damage));
            if (absorbed <= 0) return damage;
            amount -= absorbed; HitAt = Time.time; HitPosition = contact; HitRevision++;
            if (amount <= 0) End(true);
            return damage - absorbed;
        }
        void Update()
        {
            // 원격 표시가 먼저 만료되어도 파괴 이벤트 번호는 방장 값만 사용합니다.
            if (!ValleyNetworkRules.CanDamage) return;
            if (amount > 0 && (!health || health.Dead || Time.time >= expires)) End(false);
        }
        void End(bool broken)
        { amount = 0; expires = 0; WasBroken = broken; EndedAt = Time.time; EndRevision++; }
        // 피해를 다시 계산하지 않고 방장의 흡수 잔량과 피격/파괴 연출만 반영합니다.
        internal void ApplyNetwork(float value, float capacity, float remaining, float grantAge,
            int grantRevision, int hitRevision, int endRevision, Vector3 contact, bool broken)
        {
            if (GrantRevision != grantRevision) GrantedAt = Time.time - grantAge;
            if (HitRevision != hitRevision) { HitAt = Time.time; HitPosition = contact; }
            if (EndRevision != endRevision) { EndedAt = Time.time; WasBroken = broken; }
            GrantRevision = grantRevision; HitRevision = hitRevision; EndRevision = endRevision;
            Capacity = Mathf.Max(0, capacity);
            amount = health && !health.Dead && remaining > 0 ? Mathf.Clamp(value, 0, Capacity) : 0;
            expires = Time.time + Mathf.Max(0, remaining);
        }
        public void Clear() { Capacity = 0; amount = 0; expires = 0; EndedAt = -100; }
        void OnDisable() { Clear(); }
    }
}
