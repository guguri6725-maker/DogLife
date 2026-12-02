using System.Collections.Generic;
using UnityEngine;
namespace DogLife
{
    // 계절 이동으로 승인된 경우에만 소지품과 골드를 다음 씬에 전달합니다.
    public sealed class RunEconomy : MonoBehaviour
    {
        public PlayerInventory inventory;
        [SerializeField, Min(0)] int gold;
        // 일반 몬스터는 한 마리당 20G를 지급합니다.
        [SerializeField, Min(0)] int monsterReward=20, bossReward=100;
        public int Gold=>gold;
        [SerializeField, Min(0)] int healingPotions;
        public int HealingPotions=>healingPotions;
        [SerializeField, Min(0)] float healingPotionCooldown=5f;
        float nextHealingPotionAt;
        public float HealingPotionCooldownRemaining=>Mathf.Max(0,nextHealingPotionAt-Time.time);
        float potionRecoveryStarted, potionRecoveryDuration, potionRecoveryApplied;
        CombatHealth potionRecoveryTarget;
        public float HealingPotionEffectRemaining => potionRecoveryDuration > 0
            ? Mathf.Max(0, potionRecoveryDuration - (Time.time - potionRecoveryStarted)) : 0;
        public float HealingPotionEffectProgress => potionRecoveryDuration > 0
            ? Mathf.Clamp01((Time.time - potionRecoveryStarted) / potionRecoveryDuration) : 0;
        public void SetHealingPotions(int value){healingPotions=Mathf.Max(0,value);}
        // 구매는 보관만 하고, 실제 사용에 성공했을 때만 한 개를 소모합니다.
        public bool TryBuyHealingPotion(int price)
        {
            if(healingPotions==int.MaxValue||!Spend(price))return false;
            healingPotions++;return true;
        }
        public bool CanUseHealingPotion(out string message, bool fromInventory=false, float recoveryDuration=0)
        {
            message="지금은 물약을 사용할 수 없습니다.";
            // 가방 안의 물약 클릭만 허용하며 다른 창·연출·사망·쿨타임 제한은 그대로 적용합니다.
            bool inventoryUse=fromInventory&&ValleyInventory.IsOpen&&ValleyInventory.Instance.economy==this;
            bool inputBlocked=inventoryUse?SkillWindow.BlocksMovementInput:SkillWindow.BlocksGameplayInput;
            if(!inventory || (!ValleyNetworkRules.Active && (BossCinematicUI.Hidden||StoryBook.BlocksInput||GameSettingsWindow.IsOpen||EconomyWindow.BlocksInput||inputBlocked||SeasonLoadingScreen.IsLoading||Time.timeScale<=0)))return false;
            var hp=inventory.GetComponent<CombatHealth>();
            if(!hp||hp.Dead||hp.RecoveryBlocked)return false;
            if(healingPotions<=0){message="회복 물약이 없습니다.";return false;}
            // 지속 회복 물약은 풀피·회복 중에도 사용하고, 기존 즉시 회복 방식만 제한을 유지합니다.
            if(recoveryDuration<=0)
            {
                if (HealingPotionCooldownRemaining > 0 || HealingPotionEffectRemaining > 0)
                {
                    message = ValleyFusionRoomService.IsValleyScene(gameObject.scene.path)
                        ? "회복 물약 효과가 진행 중입니다." : "물약 재사용까지 " + Mathf.CeilToInt(HealingPotionCooldownRemaining) + "초";
                    return false;
                }
                if(hp.Current>=hp.maxHealth){message="체력이 가득 찼습니다.";return false;}
            }
            return true;
        }
        public bool TryUseHealingPotion(out string message, bool fromInventory=false, float recoveryDuration=0)
        {
            if(!CanUseHealingPotion(out message,fromInventory,recoveryDuration))return false;
            var hp=inventory.GetComponent<CombatHealth>();
            if(recoveryDuration>0)
            {
                // 재사용 시 이 프레임까지의 회복을 반영한 뒤 시간만 초기화합니다. 회복 속도는 중첩하지 않습니다.
                UpdatePotionRecovery();
                potionRecoveryTarget=hp;potionRecoveryStarted=Time.time;
                potionRecoveryDuration=recoveryDuration;potionRecoveryApplied=0;
            }
            else if(!hp.TryHeal(1))return false;
            healingPotions--;nextHealingPotionAt=recoveryDuration>0?0:Time.time+healingPotionCooldown;
            message=recoveryDuration>0?"체력 1칸을 서서히 회복합니다.":"체력 1칸 회복";return true;
        }
        public void ApplyNetworkRecovery(float remaining)
        { potionRecoveryDuration = remaining > 0 ? 5 : 0; potionRecoveryStarted = Time.time - (5 - remaining); }
        public void BecomeLocalEconomy() { Instance = this; }
        void Update() { if(ValleyNetworkRules.CanDamage)UpdatePotionRecovery(); }
        void UpdatePotionRecovery()
        {
            if(potionRecoveryDuration<=0)return;
            if(!potionRecoveryTarget||potionRecoveryTarget.Dead||potionRecoveryTarget.RecoveryBlocked)
            {potionRecoveryDuration=0;return;}
            // 누적 목표량의 차이만 회복해 프레임률과 일시정지에 관계없이 총 한 칸을 유지합니다.
            float amount=HealingPotionEffectProgress;
            float delta=amount-potionRecoveryApplied;
            if(delta>0)potionRecoveryTarget.TryHeal(delta);
            potionRecoveryApplied=amount;
            if(amount>=1)potionRecoveryDuration=0;
        }
        public static RunEconomy Instance {get;private set;}
        static List<InventoryWeapon> carried;
        static int carriedGold, equippedIndex,carriedActiveSlot,carriedPotions;
        static int[] carriedSlots;
        static float carriedKarma;
        static float carriedHealth,carriedMaxHealth,carriedDash;
        static string[] carriedRelics;
        public static void ClearCarry(){carried=null;destination=null;carriedRelics=null;}
        public void SetGold(int value){gold=Mathf.Max(0,value);}
        static string destination;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetRun(){Instance=null;carried=null;destination=null;carriedRelics=null;}
        void Awake()
        {
            if(ValleyNetworkRules.Local(this))Instance=this;
            if (ValleyNetworkRules.Active || ValleyFusionRoomService.IsValleyScene(gameObject.scene.path)) return;
            // F5 재시작이나 타이틀에서 새로 입장하면 상품과 합성 사용 기록도 초기화합니다.
            if(carried==null||gameObject.scene.path!=destination)EconomyStation.ResetForNewRun();
        }
        void Start()
        {
            if (ValleyNetworkRules.Active || ValleyFusionRoomService.IsValleyScene(gameObject.scene.path)) return;
            if(SeasonRunSave.Apply(this)){ClearCarry();SeasonRunSave.RecordEntry(this);return;}
            if(carried!=null&&gameObject.scene.path==destination)
            {
                gold=carriedGold;healingPotions=carriedPotions;inventory.RestoreRunInventory(carried,equippedIndex,carriedSlots,carriedActiveSlot);
                var karma=inventory.GetComponent<PlayerKarma>();if(karma)karma.SetValue(carriedKarma);
                var hp=inventory.GetComponent<CombatHealth>();if(hp&&carriedMaxHealth>0)hp.RestoreCheckpoint(carriedHealth,carriedMaxHealth);
                var motor=inventory.GetComponent<PlayerMotor>();if(motor)motor.dashCooldown=carriedDash;
                RelicLoadout.Get(inventory.gameObject).RestoreIds(carriedRelics);
            }
            carried=null;destination=null;carriedRelics=null;
            SeasonRunSave.RecordEntry(this);
        }
        void OnDestroy(){if(Instance==this)Instance=null;}
        public bool Spend(int amount){if(amount<0||gold<amount)return false;gold-=amount;return true;}
        public void Add(int amount){gold=(int)System.Math.Min(int.MaxValue,(long)gold+Mathf.Max(0,amount));}
        public void CarryTo(string scene)
        {
            if(!inventory)return;
            carriedSlots=inventory.SlotIndices();carriedActiveSlot=inventory.ActiveSlot;
            carried=new List<InventoryWeapon>(inventory.OwnedWeapons);carriedGold=gold;destination=scene;equippedIndex=-1;
            carriedPotions=healingPotions;
            var karma=inventory.GetComponent<PlayerKarma>();carriedKarma=karma?karma.Value:0;
            var hp=inventory.GetComponent<CombatHealth>();carriedHealth=hp?hp.Current:5;carriedMaxHealth=hp?hp.maxHealth:5;
            var motor=inventory.GetComponent<PlayerMotor>();carriedDash=motor?motor.dashCooldown:1;
            carriedRelics=inventory.GetComponent<RelicLoadout>()?.Ids()??new string[0];
            for(int i=0;i<carried.Count;i++)if(inventory.GetInstanceId(i)==inventory.EquippedInstanceId)equippedIndex=i;
        }
        public void Reward(CombatHealth target)
        {
            if(!target||target.player||target.practiceTarget)return;
            bool boss=target.GetComponent<FrozenKnightBoss>()||target.GetComponent<SpringBoarBoss>()||target.GetComponent<KrakenBoss>()||target.GetComponent<HarvestReaperBoss>();
            var stage=target.GetComponent<StageEnemy>();boss|=stage&&stage.boss;
            // 얼음벽·훈련 더미처럼 체력만 있는 구조물은 처치 보상에서 제외합니다.
            bool enemy=boss||stage||target.GetComponent<FallMonsterEnemy>()||target.GetComponent<SummerMonsterEnemy>()||target.GetComponent<WinterMonsterEnemy>()||target.GetComponent<BlossomSkeletonEnemy>()||target.GetComponent<BlossomSpiritEnemy>()||target.GetComponent<FloralDeerEnemy>()||target.GetComponent<SakuraRabbitEnemy>();
            if(enemy)Add(boss?bossReward:monsterReward);
        }
    }
}
