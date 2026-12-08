using UnityEngine;
using UnityEngine.UI;

namespace DogLife
{
    public sealed partial class BasicWeaponCombat
    {
        [Header("SpringValley 강공격")]
        public bool valleyHeavyAttackEnabled;
        [Min(.1f)] public float heavyChargeSeconds = 2f;
        public Image heavyChargeRing;
        public LineRenderer heavyAttackTrail;
        public ValleyHeavyAttackVfx heavyEffects;
        [Tooltip("강공격 1타 / 2타의 기본 무기 피해 배율")]
        public Vector2 heavyDamage = new Vector2(1.2f, 1.8f);
        bool heavyPending, heavyRunning, heavyPosed;
        InventoryWeapon heavyItem;
        SpiritFlyingSword heavySword;
        float heavyPressedAt, heavyStartedAt, heavyPreviousAge, heavyGrains, heavyTravelDistance;
        int heavyStrike = -1;
        Vector3 heavyHeading, heavyLastCentre, heavyEntryOffset;
        Quaternion heavyEntryRotation;
        readonly Vector3[] heavyTrailPoints = new Vector3[24];
        public bool HeavyRunning => heavyRunning;
        public float HeavyChargeAmount => heavyPending ? Mathf.Clamp01((Time.time - heavyPressedAt) / heavyChargeSeconds) : 0;
        internal int HeavyReleaseKind { get; private set; }
        bool HeavyAxe => heavyItem && heavyItem.weaponCategory == InventoryWeapon.WeaponCategory.Axe;
        // 1타의 무게는 유지하고, 연결과 2타의 내려찍기만 빠르게 이어집니다.
        float HeavyDuration => HeavyAxe ? 1.12f : .94f;
        float HeavyStart(int strike) => strike == 0 ? .08f : HeavyAxe ? .56f : .45f;
        float HeavyCut(int strike) => HeavyAxe ? (strike == 0 ? .34f : .23f) : (strike == 0 ? .28f : .17f);
        bool HeavyInvalid => Interrupted || !Ready || inventory.EquippedWeapon != heavyItem || weapons.SkillCasting;

        bool TryPressHeavy()
        {
            if (!valleyHeavyAttackEnabled || !inventory || !inventory.EquippedWeapon) return false;
            var category = inventory.EquippedWeapon.weaponCategory;
            if (category != InventoryWeapon.WeaponCategory.Sword && category != InventoryWeapon.WeaponCategory.Axe) return false;
            if (heavyPending || heavyRunning || !CanPressAttack || Interrupted) return true;
            heavyItem = inventory.EquippedWeapon;
            heavyPressedAt = Time.time; heavyPending = true; heavyPosed = false; heavyGrains = 0;
            UpdateHeavyRing();
            return true;
        }

        bool ReleaseHeavy(int hostDecision)
        {
            if (!heavyPending) return heavyRunning;
            if (hostDecision == 3 || HeavyInvalid) { Cancel(); HeavyReleaseKind = 3; return true; }
            // 방장이 보낸 완충 판정을 사용해 지연으로 강공격이 기본공격으로 바뀌지 않게 합니다.
            bool full = hostDecision == 2 || (hostDecision < 0 && HeavyChargeAmount >= 1f);
            if (!full)
            {
                CancelHeavy(); HeavyReleaseKind = 1;
                PressBasicAttack(); attackHeld = false;
                return true;
            }
            if (!heavyPosed && !PrepareHeavyVisual()) { Cancel(); HeavyReleaseKind = 3; return true; }
            heavyPending = false; heavyRunning = true; HeavyReleaseKind = 2;
            heavyStartedAt = Time.time; heavyPreviousAge = 0; heavyStrike = -1;
            heavyTravelDistance = Mathf.Max(0, motor.dashSpeed * motor.dashDuration) * .7f;
            heavyLastCentre = swordSpirit.SwordCentre;
            weapons.RefreshAimDirection(); heavyHeading = FlatHeavyHeading();
            motor.FaceForAttack(heavyHeading); motor.StopForAttack();
            UpdateHeavyRing();
            return true;
        }

        Vector3 FlatHeavyHeading()
        {
            var flat = Vector3.ProjectOnPlane(weapons.AimDirection, Vector3.up).normalized;
            return flat.sqrMagnitude > .01f ? flat : motor.Facing;
        }

        bool PrepareHeavyVisual()
        {
            // 기존 콤보의 피해 구간을 끝낸 다음 장착 무기의 표현만 넘겨받습니다.
            EndAttack(false);
            karmaAttackSpeed = karma ? karma.AttackSpeedMultiplier : 1f;
            swordSpirit = GetComponent<PlayerSpiritVisual>();
            if (!swordSpirit || !swordSpirit.isActiveAndEnabled) return false;
            if (HeavyAxe)
            {
                if (!EnsureAxe(swordSpirit) || !floatingAxe.BeginSkillPose()) return false;
                heavyEntryOffset = floatingAxe.BladeCentre - swordSpirit.SwordCentre;
                heavyEntryRotation = floatingAxe.model.rotation;
            }
            else
            {
                heavySword = swordSpirit.AcquireHeavySword();
                if (!heavySword) return false;
                heavyEntryOffset = heavySword.HeavyTip - swordSpirit.SwordCentre;
                heavyEntryRotation = heavySword.transform.rotation;
            }
            heavyPosed = true;
            return true;
        }

        bool UpdateHeavy()
        {
            if (!heavyPending && !heavyRunning) return false;
            if (HeavyInvalid) { Cancel(); return true; }
            UpdateHeavyRing();
            if (heavyPending)
            {
                // 짧은 클릭은 기존 콤보를 유지하고, 길게 누를 때만 무기를 뒤로 모읍니다.
                if (Time.time - heavyPressedAt < .16f) return false;
                if (!heavyPosed && !PrepareHeavyVisual()) { Cancel(); return true; }
                weapons.RefreshAimDirection(); heavyHeading = FlatHeavyHeading(); motor.FaceForAttack(heavyHeading);
                HeavyPose(0, 0, swordSpirit.SwordCentre, out var target, out var rotation);
                float u = Mathf.SmoothStep(0, 1, (Time.time - heavyPressedAt - .16f) / .48f);
                SetHeavyPose(Vector3.Lerp(swordSpirit.SwordCentre + heavyEntryOffset, target, u),
                    Quaternion.Slerp(heavyEntryRotation, rotation, u));
                heavyGrains += Time.deltaTime * Mathf.Lerp(8, 32, HeavyChargeAmount);
                while (heavyGrains >= 1) { swordSpirit.EmitSwordCharge(target); heavyGrains--; }
                return true;
            }
            float age = Mathf.Min(Time.time - heavyStartedAt, HeavyDuration);
            var centre = swordSpirit.SwordCentre;
            for (int strike = 0; strike < 2; strike++)
            {
                float begin = HeavyStart(strike), end = begin + HeavyCut(strike);
                if (age <= begin || heavyPreviousAge >= end) continue;
                if (heavyStrike != strike)
                {
                    heavyStrike = strike; axeContactThisStrike = false; weapons.BeginSweptMelee();
                    GameAudio.WeaponAttack(heavyItem, strike == 0 ? 0 : 2, transform.position);
                    StrikePerformed?.Invoke(heavyHeading, 0);
                }
                // 각 타격의 실제 날이 지나간 구간 전체를 검사하며 같은 적은 한 번만 맞습니다.
                float from = Mathf.Clamp01((heavyPreviousAge - begin) / HeavyCut(strike));
                float to = Mathf.Clamp01((age - begin) / HeavyCut(strike));
                if (heavyEffects)
                {
                    // 프레임 속도와 무관하게 날의 경로에 일곱 번의 작은 폭발을 남깁니다.
                    for (int burst = 0; burst < 7; burst++)
                    {
                        float progress = .08f + burst * .145f;
                        if (from >= progress || to < progress) continue;
                        float blend = Mathf.InverseLerp(from, to, progress);
                        HeavyPose(strike, progress, Vector3.Lerp(heavyLastCentre, centre, blend), out var flare, out _);
                        heavyEffects.Cut(flare, heavyHeading, strike == 1, HeavyAxe);
                    }
                }
                int count = Mathf.Max(1, Mathf.CeilToInt((to - from) * 40));
                HeavyPose(strike, from, heavyLastCentre, out var previous, out var previousRotation);
                for (int i = 1; i <= count; i++)
                {
                    float t = i / (float)count;
                    var origin = Vector3.Lerp(heavyLastCentre, centre, t);
                    HeavyPose(strike, Mathf.Lerp(from, to, t), origin, out var point, out var rotation);
                    SweepHeavy(origin, previous, previousRotation, point, rotation, heavyDamage[strike]);
                    previous = point; previousRotation = rotation;
                }
                if (heavyPreviousAge < end && age >= end && strike == 1) HeavyGroundImpact(previous);
            }
            HeavyVisualAt(age, centre, out var position, out var turn);
            SetHeavyPose(position, turn);
            DrawHeavyTrail(age, centre);
            heavyPreviousAge = age; heavyLastCentre = centre;
            if (age >= HeavyDuration) CancelHeavy();
            return true;
        }

        void HeavyPose(int strike, float progress, Vector3 centre, out Vector3 point, out Quaternion rotation)
        {
            var right = Vector3.Cross(Vector3.up, heavyHeading);
            float u = Mathf.SmoothStep(0, 1, progress);
            Vector3 radial, tangent;
            if (strike == 0)
            {
                float angle = Mathf.Lerp(112, -100, u) * Mathf.Deg2Rad;
                radial = right * Mathf.Sin(angle) + heavyHeading * Mathf.Cos(angle);
                tangent = -right * Mathf.Cos(angle) + heavyHeading * Mathf.Sin(angle) - Vector3.up * .35f;
                point = centre + radial * (HeavyAxe ? 2.55f : 2.75f) + Vector3.up * Mathf.Lerp(1.35f, -.35f, u);
                radial = (radial + Vector3.up * Mathf.Lerp(.35f, -.15f, u)).normalized;
            }
            else
            {
                float angle = Mathf.Lerp(-42, 105, u) * Mathf.Deg2Rad;
                var plane = (heavyHeading - right * .24f).normalized;
                radial = Vector3.up * Mathf.Cos(angle) + plane * Mathf.Sin(angle);
                tangent = -Vector3.up * Mathf.Sin(angle) + plane * Mathf.Cos(angle);
                point = centre + heavyHeading * .5f + right * .35f + radial * (HeavyAxe ? 2.55f : 2.8f)
                    + Vector3.up * Mathf.Lerp(.55f, -.30f, u);
            }
            point.y = Mathf.Max(swordSpirit.SwordFloor + .18f, point.y);
            // 도끼는 실제 날(-X), 검은 칼끝(+Y)이 진행 방향을 따라가게 회전합니다.
            var normal = Vector3.Cross(radial, tangent).normalized;
            rotation = Quaternion.LookRotation(normal, radial);
        }

        void HeavyVisualAt(float age, Vector3 centre, out Vector3 point, out Quaternion rotation)
        {
            float firstEnd = HeavyStart(0) + HeavyCut(0), secondStart = HeavyStart(1);
            if (age <= firstEnd) { HeavyPose(0, Mathf.Clamp01((age - HeavyStart(0)) / HeavyCut(0)), centre, out point, out rotation); return; }
            if (age < secondStart)
            {
                HeavyPose(0, 1, centre, out var from, out var fromRotation);
                HeavyPose(1, 0, centre, out var to, out var toRotation);
                float u = Mathf.SmoothStep(0, 1, (age - firstEnd) / (secondStart - firstEnd));
                point = Vector3.Lerp(from, to, u) - heavyHeading * (Mathf.Sin(u * Mathf.PI) * .5f);
                rotation = Quaternion.Slerp(fromRotation, toRotation, u); return;
            }
            HeavyPose(1, Mathf.Clamp01((age - secondStart) / HeavyCut(1)), centre, out point, out rotation);
        }

        void SetHeavyPose(Vector3 point, Quaternion rotation)
        {
            if (HeavyAxe && floatingAxe) floatingAxe.PoseSkill(point, rotation);
            else if (heavySword) heavySword.PoseHeavy(point, rotation);
        }

        void SweepHeavy(Vector3 origin, Vector3 from, Quaternion fromRotation, Vector3 to, Quaternion rotation, float power)
        {
            if (HeavyAxe) floatingAxe.SweepHeavy(weapons, heavyItem, origin, from, fromRotation, to, rotation, power);
            else
            {
                var a = from + heavySword.HeavyRootOffset(fromRotation);
                var b = to + heavySword.HeavyRootOffset(rotation);
                for (int i = 0; i <= 5; i++)
                    weapons.ApplySweptMelee(heavyItem, origin, Vector3.Lerp(a, from, i / 5f), Vector3.Lerp(b, to, i / 5f), .32f, power);
                weapons.ApplySweptMelee(heavyItem, origin, b, to, .32f, power);
            }
            weapons.ApplySweptMelee(heavyItem, origin, from, to, HeavyAxe ? .80f : .55f, power);
        }

        void DrawHeavyTrail(float age, Vector3 centre)
        {
            if (!heavyAttackTrail) return;
            int strike = age >= HeavyStart(1) ? 1 : 0;
            float start = HeavyStart(strike), end = start + HeavyCut(strike);
            float fade = Mathf.Clamp01((age - start) / .025f) * Mathf.Clamp01((end + .23f - age) / .23f);
            heavyAttackTrail.enabled = fade > .001f;
            if (!heavyAttackTrail.enabled) return;
            float head = Mathf.Min(age, end), tail = Mathf.Max(start, head - .27f);
            for (int i = 0; i < heavyTrailPoints.Length; i++)
                HeavyPose(strike, (Mathf.Lerp(head, tail, i / (float)(heavyTrailPoints.Length - 1)) - start) / HeavyCut(strike),
                    centre, out heavyTrailPoints[i], out _);
            heavyAttackTrail.positionCount = heavyTrailPoints.Length; heavyAttackTrail.SetPositions(heavyTrailPoints);
            heavyAttackTrail.widthMultiplier = (HeavyAxe ? 3.7f : 2.8f) * fade;
        }

        void HeavyGroundImpact(Vector3 point)
        {
            if (heavyEffects)
            {
                if (Physics.Raycast(point + Vector3.up * 2, Vector3.down, out var floor, 4f, motor.groundMask, QueryTriggerInteraction.Ignore))
                    heavyEffects.Slam(floor.point, heavyHeading, HeavyAxe);
                else heavyEffects.Cut(point, heavyHeading, true, HeavyAxe);
                return;
            }
            if (HeavyAxe && floatingAxe.impactPrefab)
            {
                if (Physics.Raycast(point + Vector3.up, Vector3.down, out var hit, 2f, motor.groundMask, QueryTriggerInteraction.Ignore))
                    Instantiate(floatingAxe.impactPrefab, hit.point, Quaternion.identity).Burst(heavyHeading, true, true, false);
            }
            else swordSpirit.EmitSwordGroundPulse(point, 1.35f);
        }

        internal Vector3 HeavyLungeVelocity
        {
            get
            {
                if (!heavyRunning) return Vector3.zero;
                float age = Time.time - heavyStartedAt, speed = 0;
                for (int i = 0; i < 2; i++)
                {
                    float duration = HeavyCut(i), start = HeavyStart(i);
                    // 속도 곡선을 적분해 빠른 2타도 고정 프레임 간격에 따라 돌진 거리가 달라지지 않습니다.
                    float a = Mathf.Clamp01((age - Time.fixedDeltaTime - start) / duration);
                    float b = Mathf.Clamp01((age - start) / duration);
                    float fraction = b * b * (3 - 2 * b) - a * a * (3 - 2 * a);
                    speed += heavyTravelDistance * (i == 0 ? .57f : .43f) * fraction / Time.fixedDeltaTime;
                }
                return heavyHeading * speed;
            }
        }

        void UpdateHeavyRing()
        {
            if (!heavyChargeRing) return;
            heavyChargeRing.enabled = heavyPending && ValleyNetworkRules.Local(this);
            heavyChargeRing.fillAmount = HeavyChargeAmount;
            heavyChargeRing.color = new Color(1, 1, 1, HeavyChargeAmount >= 1 ? 1 : .85f);
        }

        void CancelHeavy()
        {
            heavyPending = heavyRunning = false;
            if (heavyPosed)
            {
                if (floatingAxe && HeavyAxe) floatingAxe.EndSkillPose();
                if (heavySword) heavySword.EndHeavyPose();
            }
            heavyPosed = false; heavyItem = null; heavyStrike = -1;
            if (heavyAttackTrail) heavyAttackTrail.enabled = false;
            UpdateHeavyRing();
        }
    }
}
