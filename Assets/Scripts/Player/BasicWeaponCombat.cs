using UnityEngine;
namespace DogLife
{
    [RequireComponent(typeof(PlayerInventory),typeof(PlayerWeapons),typeof(PlayerMotor))]
    public sealed partial class BasicWeaponCombat : MonoBehaviour
    {
        public BasicWeaponMoveset[] movesets;
        public Animator animator;
        [Tooltip("Hierarchy에서 제작한 일반형·합성형 공용 근접 콤보 효과 프리팹")]
        public SynthesizedComboVfx synthesizedComboVfx;
        [Tooltip("합성형 공격에만 추가하는 금빛 주변 효과 프리팹")]
        public SynthesizedComboVfx synthesizedSurroundVfx;
        SynthesizedComboVfx chargeSurround;
        float nextChargeSurround;
        // 일반형도 같은 궤적을 사용하되 기존 공격 사거리와 피해량은 유지합니다.
        public bool UsesSynthesizedComboVfx=>synthesizedComboVfx&&item&&!SingleAttack;
        [SerializeField] float continuationGrace=.15f;
        PlayerInventory inventory;
        PlayerMotor motor;
        PlayerWeapons weapons;
        ValleyPotionUse potionUse;
        CombatHealth health;
        PlayerKarma karma;
        float karmaAttackSpeed=1f;
        public float KarmaDamageMultiplier=>1f/karmaAttackSpeed;
        BasicWeaponMoveset move, spiritSwordMoveset;
        PlayerSpiritVisual swordSpirit;
        SpiritFloatingBow floatingBow;
        bool spiritBow;
        float SwordCutSeconds => .14f / AttackSpeed;
        // 막타는 검에 빛을 모으는 선딜 뒤에 소리·검격·피해 판정을 함께 실행합니다.
        float SwordWindupSeconds => FinishingStep ? .22f / AttackSpeed : 0f;
        [SerializeField, Min(0f)] float swordPenultimateRecovery = .10f;
        [SerializeField, Min(0f)] float swordFinisherRecovery = .24f;
        float SwordRecoverySeconds => (FinishingStep ? swordFinisherRecovery
            : step == move.attacks.Length - 2 ? swordPenultimateRecovery : 0f) / AttackSpeed;

        const float SwordLinkGrace = .58f;
        bool DoubleCut => move.secondaryStrikeTimes[step] > 0f;
        internal bool GuidedSword => move && move == spiritSwordMoveset;
        bool FinishingStep => GuidedAxe ? step == ValleyFloatingAxe.ComboCount - 1 : GuidedSword ? step == move.attacks.Length - 1 : step == 2;
        // 명중 연출만 마지막 검 콤보를 구분하며 피해량과 공격 타이밍은 바꾸지 않습니다.
        internal bool SpiritSwordFinisher => GuidedSword && FinishingStep;
        int PresentationStep => !GuidedSword ? step : FinishingStep ? 2 : step % 2;
        InventoryWeapon item;
        int step=-1;
        float started,endsAt;
        float queuedUntil;
        static readonly int AttackSpeedParameter=Animator.StringToHash("WeaponAttackSpeed");
        float AttackSpeed=>move?Mathf.Max(.1f,move.attackSpeed)*(item&&item.weaponForm==InventoryWeapon.WeaponForm.Synthesized?Mathf.Max(.1f,move.synthesizedAttackSpeed):1f)*karmaAttackSpeed:1f;
        float ComboBuffer=>Mathf.Clamp(move.inputBuffer,0,.1f)/AttackSpeed;
        float AttackElapsed=>(Time.time-started)*AttackSpeed;
        float ComboLinkTime=>started+move.attacks[step].length*move.comboLinkNormalized/AttackSpeed;
        float ComboGrace=>Mathf.Min(.1f,continuationGrace)/AttackSpeed;
        bool queued,struck,secondStruck;
        bool attackSoundPlayed,secondarySoundPlayed;
        int thrustSounds;
        Vector3 direction;
        [SerializeField,Range(0,.15f),Tooltip("실제 타격 직후에만 방향을 고정하는 시간")] private float strikeFacingLock=.045f;
        float facingLockedUntil;
        public bool LocksFacing=>heavyRunning || step>=0&&(Time.time<facingLockedUntil||CombatFeedback.Paused(this));
        const string DaggerLayer="Blade Upper Body";
        bool upperBodyAttack;
        [SerializeField] private float bowChargeSeconds=1.2f;
        [SerializeField, Min(0f)] float spiritBowRecoverySeconds;
        float nextBowDrawAt;
        [SerializeField] private float spearThrustInterval=.08f;
        bool charging;
        GameAudio.Handle chargeSound;
        float chargeStarted,shotCharge;
        int thrustCount;
        int spearFinisherThreshold=12;
        RelicLoadout relics;
        RelicCombatEffects relicEffects;
        bool attackHeld;
        float nextWhirlwind,whirlwindEnds,whirlwindStarts;
        bool whirlwindLooping,whirlwindRecovering;
        [SerializeField,Min(.2f)] float whirlwindDuration=2f;
        [SerializeField] float whirlwindInterval=.24f,whirlwindTickPower=.45f;
        public bool RelicChannel=>!GuidedAxe&&step==2&&item&&relics&&(item.weaponCategory==InventoryWeapon.WeaponCategory.Axe&&relics.Has(RelicEffect.AxeWhirlwind,item.weaponCategory)||item.weaponCategory==InventoryWeapon.WeaponCategory.Spear&&relics.Has(RelicEffect.SpearStorm,item.weaponCategory));
        bool Whirlwind=>RelicChannel&&item.weaponCategory==InventoryWeapon.WeaponCategory.Axe;

        int damageNumberGroup;
        public int DamageNumberGroup=>item&&item.weaponCategory==InventoryWeapon.WeaponCategory.Spear&&step==2?damageNumberGroup:0;
        BoneWeaponProjectile activeBoomerang;
        LineRenderer chargeArrow;
        BowChargeVisual chargeEffect;
        // Presentation follows the same strike clock as the damage and projectile paths.
        public event System.Action<Vector3, float> StrikePerformed;
        public float StrikePreparation
        {
            get
            {
                if (charging) return ChargeAmount;
                if (step < 0 || !IsAttacking || Whirlwind) return 0;
                float first = move.strikeTimes[step];
                float elapsed = AttackElapsed;
                if (!struck && thrustCount == 0) return Mathf.Clamp01(elapsed / Mathf.Max(.01f, first));
                if (item.weaponCategory == InventoryWeapon.WeaponCategory.Spear && step == 2 && thrustCount < spearFinisherThreshold)
                    return Mathf.InverseLerp(first + (thrustCount - 1) * spearThrustInterval, first + thrustCount * spearThrustInterval, elapsed);
                if (!secondStruck && move.secondaryStrikeTimes != null && step < move.secondaryStrikeTimes.Length && move.secondaryStrikeTimes[step] > first)
                    return Mathf.InverseLerp(first, move.secondaryStrikeTimes[step], elapsed);
                return 0;
            }
        }

        internal bool SpiritBow => spiritBow;
        public bool IsCharging=>charging || heavyPending;
        public bool IsBowCharging=>charging;
        // 활 클립은 옆으로 서는 자세이므로 모델 전체의 방향으로 조준축을 맞춥니다.
        public float VisualYawOffset=>!spiritBow&&move&&move.bowDrawClip&&item&&item.weaponCategory==InventoryWeapon.WeaponCategory.Bow?move.bowVisualYawOffset:0;
        public bool BoomerangInFlight=>activeBoomerang;
        public float ChargeAmount=>charging?Mathf.Clamp01((Time.time-chargeStarted)*AttackSpeed/Mathf.Max(.1f,bowChargeSeconds)):shotCharge;
        public int ComboStep=>step+1;
        // 연속 찌르기는 첫 판정만 슬로를 허용해 이후 연타의 속도를 유지합니다.
        public bool AllowsMeleeHitSlow=>!heavyRunning&&(!item||item.weaponCategory!=InventoryWeapon.WeaponCategory.Spear||step!=2||thrustCount==1);
        public bool LightMeleeHitSlow=>step>=0&&(GuidedAxe || GuidedSword ? !FinishingStep : step<2);
        // 조작 연습에서 실제 콤보 입력 가능 구간을 안내합니다.
        public bool ComboInputWindow=>GuidedAxe || GuidedSword || IsAttacking&&!SingleAttack&&move&&step>=0&&step<move.attacks.Length-1&&Time.time>=ComboLinkTime-ComboBuffer;
        // 3타 완주 보상. 창은 12회 전체에 나눠 적용해 연타 횟수를 유지합니다.
        public float MeleeFinishBonus=>heavyRunning||GuidedAxe?1:FinishingStep&&item?(item.weaponCategory==InventoryWeapon.WeaponCategory.Axe?1.25f:item.weaponCategory==InventoryWeapon.WeaponCategory.Dagger?1.35f:1.3f):1;
        public bool MeleeFinisher=>heavyRunning ? heavyStrike==1 : FinishingStep&&item&&(item.weaponCategory!=InventoryWeapon.WeaponCategory.Spear||thrustCount>=spearFinisherThreshold);
        public float MeleePoise=>heavyRunning ? (heavyStrike==1?35:16) : item?(item.weaponCategory==InventoryWeapon.WeaponCategory.Spear&&step==2?(thrustCount>=spearFinisherThreshold?12:2):item.weaponCategory==InventoryWeapon.WeaponCategory.Axe?(FinishingStep?35:16):item.weaponCategory==InventoryWeapon.WeaponCategory.Dagger?(step==2?20:5):(FinishingStep?25:10)):0;
        public bool IsAttacking=>heavyRunning||heavyPending||charging||(step>=0&&Time.time<endsAt);
        bool UsesUpperBody=>GuidedAxe||item&&(item.weaponCategory==InventoryWeapon.WeaponCategory.Dagger||item.weaponCategory==InventoryWeapon.WeaponCategory.Bow||item.weaponCategory==InventoryWeapon.WeaponCategory.Boomerang||((item.weaponCategory==InventoryWeapon.WeaponCategory.Sword||item.weaponCategory==InventoryWeapon.WeaponCategory.Spear)&&(GuidedSword ? !FinishingStep : step<2)));
        bool SingleAttack=>item&&(item.weaponCategory==InventoryWeapon.WeaponCategory.Bow||item.weaponCategory==InventoryWeapon.WeaponCategory.Boomerang);
        public bool LocksMovement=>heavyRunning || !heavyPending&&IsAttacking&&!UsesUpperBody&&!RelicChannel;
        // 단검·활·부메랑 전체와 검·창 1·2타는 공격 중에도 점프와 앉기를 허용합니다.
        public bool LocksPosture=>heavyRunning || !heavyPending&&IsAttacking&&!GuidedAxe&&!RelicChannel&&!(item&&(item.weaponCategory==InventoryWeapon.WeaponCategory.Dagger||item.weaponCategory==InventoryWeapon.WeaponCategory.Bow||item.weaponCategory==InventoryWeapon.WeaponCategory.Boomerang||((item.weaponCategory==InventoryWeapon.WeaponCategory.Sword||item.weaponCategory==InventoryWeapon.WeaponCategory.Spear)&&step>=0&&(GuidedSword ? !FinishingStep : step<2))));
        // 기본형과 합성형은 같은 무기별 콤보와 애니메이션을 공유합니다.
        public bool Ready=>isActiveAndEnabled&&animator&&inventory&&inventory.EquippedWeapon&&!(potionUse&&potionUse.IsHolding);
        internal bool CanPressAttack => Ready && !heavyRunning && !(weapons && weapons.SkillCasting) && (Time.time >= nextBowDrawAt
            || inventory.EquippedWeapon.weaponCategory != InventoryWeapon.WeaponCategory.Bow);
        void Awake(){inventory=GetComponent<PlayerInventory>();motor=GetComponent<PlayerMotor>();weapons=GetComponent<PlayerWeapons>();potionUse=GetComponent<ValleyPotionUse>();health=GetComponent<CombatHealth>();karma=GetComponent<PlayerKarma>();relics=RelicLoadout.Get(gameObject);relicEffects=GetComponent<RelicCombatEffects>()??gameObject.AddComponent<RelicCombatEffects>();}
        // 시체 조사와 소지품 확인 중에는 직접 호출된 공격 입력도 막습니다.
        bool Interrupted=>(health&&health.Dead)||!weapons.enabled||(ValleyNetworkRules.Local(this)&&(SkillWindow.BlocksGameplayInput||ValleyItemPickup.BlocksAttackFor(this)))||(motor&&(motor.IsMantling||motor.IsKnockedBack||(motor.IsDashing&&!RelicChannel)));
        public void PressAttack()
        {
            var net = ValleyNetworkRules.Actor(this); if (net && net.Request(ValleyNetworkActor.Command.Press)) return;
            if (TryPressHeavy()) return;
            PressBasicAttack();
        }
        void PressBasicAttack()
        {
            if(!CanPressAttack||Interrupted||Whirlwind)return;
            attackHeld=true;
            if(charging)return;
            if(inventory.EquippedWeapon.weaponCategory==InventoryWeapon.WeaponCategory.Boomerang&&activeBoomerang)return;
            if(SingleAttack&&IsAttacking)return;
            if(step<0){StartCombo();return;}
            if(SingleAttack){Cancel();StartCombo();return;}
            if (GuidedAxe) { QueueAxe(); return; }
            if (GuidedSword)
            {
                if (Time.time < endsAt || (DoubleCut && !secondStruck)) queued = true;
                else Begin(Time.time <= endsAt + SwordLinkGrace && !FinishingStep ? step + 1 : 0);
                return;
            }
            if(Time.time<endsAt)
            {
                // 공격 초반의 클릭을 끝까지 보관하지 않고 연결 직전 입력 하나만 받습니다.
                float buffer=ComboBuffer;
                if(step<move.attacks.Length-1&&Time.time>=ComboLinkTime-buffer)
                {
                    queued = true;
                    queuedUntil = Time.time + buffer;
                }
                return;
            }
            if(step<move.attacks.Length-1&&Time.time<=endsAt+ComboGrace)Begin(step+1);else StartCombo();
        }
        void StartCombo()
        {
            item=inventory.EquippedWeapon;move=null;
            foreach(var candidate in movesets)if(candidate&&candidate.category==item.weaponCategory){move=candidate;break;}
            if(!move||move.attacks==null||move.attacks.Length==0)return;
            if (item.weaponCategory == InventoryWeapon.WeaponCategory.Sword
                && TryGetComponent(out swordSpirit) && swordSpirit.isActiveAndEnabled
                && !(relics && (relics.Has(RelicEffect.SwordSpin, item.weaponCategory)
                    || relics.Has(RelicEffect.SwordFinisherSurge, item.weaponCategory))))
            {
                if (!spiritSwordMoveset) spiritSwordMoveset = Resources.Load<BasicWeaponMoveset>("VFX/SpiritSwordMoveset");
                if (spiritSwordMoveset) move = spiritSwordMoveset;
            }
            spiritBow = item.weaponCategory == InventoryWeapon.WeaponCategory.Bow
                && TryGetComponent(out swordSpirit) && swordSpirit.isActiveAndEnabled;
            spiritAxe = floatingAxePrefab && item.weaponCategory == InventoryWeapon.WeaponCategory.Axe
                && TryGetComponent(out swordSpirit) && swordSpirit.isActiveAndEnabled;
            Begin(0);
            if(item&&item.weaponCategory==InventoryWeapon.WeaponCategory.Bow){charging=true;chargeStarted=Time.time;shotCharge=0;chargeSound=GameAudio.Play("BowCharge",transform.position,.55f,GameAudio.WeaponPitch(item),follow:transform);}
            if (spiritBow && charging) UpdateChargeVisual();
        }
        public void ReleaseAttack() => ReleaseAttack(-1);
        internal void ReleaseAttack(int heavyDecision)
        {
            var net = ValleyNetworkRules.Actor(this); if (net && net.Request(ValleyNetworkActor.Command.Release)) return;
            HeavyReleaseKind = 0;
            if (ReleaseHeavy(heavyDecision)) return;
            attackHeld=false;
            if(!charging)return;
            if(Interrupted||inventory.EquippedWeapon!=item){Cancel();return;}
            shotCharge=ChargeAmount;charging=false;chargeSound.Stop();
            weapons.RefreshAimDirection();direction=weapons.AimDirection;if(motor)motor.FaceForAttack(direction);
            if (spiritBow)
            {
                // Remote peers replay the host's accepted inputs, even when two RPCs arrive in one frame.
                if (!net || !net.Ready || net.HasStateAuthority)
                    nextBowDrawAt = Time.time + spiritBowRecoverySeconds;
                UpdateChargeVisual();
                GameAudio.WeaponAttack(item, 0, transform.position);
                Strike();
                EndAttack(true);
                return;
            }
            // 분리된 발사 클립은 처음부터 재생하고 해당 클립의 타격 시간에 화살을 발사합니다.
            float releaseOffset=move.bowDrawClip?0:move.attacks[0].length*.45f;
            started=Time.time-releaseOffset/AttackSpeed;endsAt=started+move.attacks[0].length/AttackSpeed;
            if(move.bowDrawClip)animator.CrossFadeInFixedTime(DaggerLayer+"."+move.attacks[0].name,.06f/AttackSpeed,animator.GetLayerIndex(DaggerLayer),0);
            else animator.Play(DaggerLayer+"."+move.attacks[0].name,animator.GetLayerIndex(DaggerLayer),.45f);
            ClearChargeVisual();
        }
        void Begin(int index)
        {
            // 매 타격 시작에 고정합니다. 처치로 카르마가 바뀌어도 현재 모션·차징·피해량은 유지합니다.
            karmaAttackSpeed=karma?karma.AttackSpeedMultiplier:1f;
            damageNumberGroup=DamageNumber.NextGroup();
            facingLockedUntil=0;
            // Sample at execution, not at the buffered click or combo start.
            weapons.RefreshAimDirection();
            direction=weapons.AimDirection;
            if(motor)motor.FaceForAttack(direction);
            step=index;queued=false;queuedUntil=0;struck=false;secondStruck=false;thrustCount=0;started=Time.time;endsAt=started+move.attacks[index].length/AttackSpeed;
            if (GuidedAxe) { BeginAxe(); return; }
            if (GuidedSword)
            {
                float reach = (item.rangeDefined ? item.meleeRange : move.reach) * BoneWeaponVfx.SizeFor(item);
                endsAt = started + SwordWindupSeconds + SwordCutSeconds * (DoubleCut ? 2f : 1f) + SwordRecoverySeconds;
                swordSpirit.PrepareSword(reach, step, SwordWindupSeconds);
            }
            nextWhirlwind=0;
            whirlwindLooping=false;whirlwindRecovering=false;
            if(Whirlwind){relicEffects.BeginWhirlwind();whirlwindStarts=started+(move.axeWhirlwindEnter?move.axeWhirlwindEnter.length:move.strikeTimes[index]/AttackSpeed);whirlwindEnds=whirlwindStarts+whirlwindDuration+Mathf.Max(0,relics.Level(RelicEffect.AxeWhirlwind)-1);endsAt=whirlwindEnds+(move.axeWhirlwindExit?move.axeWhirlwindExit.length:0);}
            spearFinisherThreshold=relics?relics.SpearFinisherThreshold():12;
            attackSoundPlayed=secondarySoundPlayed=false;thrustSounds=0;
            // Animator 전체 속도가 아니라 공격 상태의 배율만 변경합니다.
            animator.SetFloat(AttackSpeedParameter,AttackSpeed);
            // 첫 두 공격의 준비 구간에서만 접근하고, 타격·대시·취소 시에는 즉시 해제합니다.
            if(motor && !GuidedSword && !spiritBow)motor.BeginMeleeApproach(item,index,item.rangeDefined?item.meleeRange:move.reach,direction,move.strikeTimes[index]/AttackSpeed);
            if(motor&&LocksMovement)motor.StopForAttack();
            upperBodyAttack=UsesUpperBody;
            int layer=upperBodyAttack?animator.GetLayerIndex(DaggerLayer):0;
            if(layer<0){Cancel();return;}
            if(upperBodyAttack)animator.SetLayerWeight(layer,1);
            else
            {
                int upperLayer=animator.GetLayerIndex(DaggerLayer);
                if(upperLayer>=0)animator.SetLayerWeight(upperLayer,0);
            }
            var openingClip=item.weaponCategory==InventoryWeapon.WeaponCategory.Bow&&move.bowDrawClip?move.bowDrawClip:move.attacks[index];
            if(Whirlwind&&move.axeWhirlwindEnter)openingClip=move.axeWhirlwindEnter;
            animator.CrossFadeInFixedTime((upperBodyAttack?DaggerLayer:"Base Layer")+"."+openingClip.name,.09f/AttackSpeed,layer,0);
            if (GuidedSword && !FinishingStep)
            {
                struck = true;
                GameAudio.WeaponAttack(item, PresentationStep, transform.position);
                Strike();
            }
        }
        void Update()
        {
            if (UpdateHeavy()) return;
            if(CombatFeedback.Paused(this))
            {
                if(step>=0){started+=Time.deltaTime;endsAt+=Time.deltaTime;if(Whirlwind){whirlwindStarts+=Time.deltaTime;whirlwindEnds+=Time.deltaTime;}}
                if(queued)queuedUntil+=Time.deltaTime;
                if(charging)chargeStarted+=Time.deltaTime;
                if(Interrupted)Cancel();return;
            }
            int upperLayer=animator?animator.GetLayerIndex(DaggerLayer):-1;
            if(upperLayer>=0&&!upperBodyAttack)animator.SetLayerWeight(upperLayer,Mathf.MoveTowards(animator.GetLayerWeight(upperLayer),0,Time.deltaTime/.14f));
            if(step<0)return;
            if(Interrupted||inventory.EquippedWeapon!=item){Cancel();return;}
            if (GuidedAxe) { UpdateAxe(); return; }
            if (GuidedSword)
            {
                if (!struck && Time.time >= started + SwordWindupSeconds)
                {
                    struck = true;
                    endsAt = Time.time + SwordCutSeconds * (DoubleCut ? 2f : 1f) + SwordRecoverySeconds;
                    GameAudio.WeaponAttack(item, PresentationStep, transform.position);
                    Strike();
                }
                if (struck && DoubleCut && !secondStruck && Time.time >= started + SwordWindupSeconds + SwordCutSeconds)
                {
                    secondStruck = true;
                    endsAt = Time.time + SwordCutSeconds + SwordRecoverySeconds;
                    GameAudio.WeaponAttack(item, PresentationStep, transform.position);
                    Strike();
                }
                if (Time.time >= endsAt)
                {
                    if (queued) Begin(FinishingStep ? 0 : step + 1);
                    else if (FinishingStep || Time.time > endsAt + SwordLinkGrace) EndAttack(true);
                }
                return;
            }
            if(!LocksFacing)
            {
                weapons.RefreshAimDirection();direction=weapons.AimDirection;
                if(motor)motor.FaceForAttack(direction);
            }
            if(charging)
            {
                weapons.RefreshAimDirection();direction=weapons.AimDirection;if(motor)motor.FaceForAttack(direction);
                // 완충 뒤에는 당기기 클립의 마지막 자세만 유지하며 발사 구간으로 넘어가지 않습니다.
                if(move.bowDrawClip)animator.Play(DaggerLayer+"."+move.bowDrawClip.name,upperLayer,Mathf.Min(.9999f,ChargeAmount));
                else animator.Play(DaggerLayer+"."+move.attacks[0].name,upperLayer,Mathf.Lerp(.02f,.42f,ChargeAmount));
                UpdateChargeVisual();return;
            }
            if(Whirlwind){
                if(Time.time<whirlwindStarts)return;
                if(Time.time>=whirlwindEnds){
                    if(!whirlwindRecovering){whirlwindRecovering=true;if(move.axeWhirlwindExit)animator.CrossFadeInFixedTime("Base Layer."+move.axeWhirlwindExit.name,.06f,0);}
                    if(Time.time>=endsAt)Cancel();return;
                }
                if(!whirlwindLooping){whirlwindLooping=true;if(move.axeWhirlwindLoop)animator.CrossFadeInFixedTime("Base Layer."+move.axeWhirlwindLoop.name,.05f,0);}

                if(Time.time>=nextWhirlwind){
                    nextWhirlwind=Time.time+Mathf.Max(.05f,whirlwindInterval)/AttackSpeed;
                    var origin=GetComponent<CapsuleCollider>().bounds.center;
                    relicEffects.Whirlwind(item,move,origin,direction,(item.rangeDefined?item.meleeRange:move.reach)*BoneWeaponVfx.SizeFor(item),whirlwindTickPower*MeleeFinishBonus*KarmaDamageMultiplier,Color.cyan);
                    weapons.NotifyRelicAttack();GameAudio.WeaponAttack(item,PresentationStep,transform.position);
                }
                return;
            }
            bool flurry=item.weaponCategory==InventoryWeapon.WeaponCategory.Spear&&step==2;
            UpdateAttackAudio(flurry);
            if(flurry)
            {
                while(thrustCount<spearFinisherThreshold&&AttackElapsed>=move.strikeTimes[step]+thrustCount*spearThrustInterval){thrustCount++;Strike();}
            }
            else if(!struck&&AttackElapsed>=move.strikeTimes[step]){struck=true;Strike();}
            if(!secondStruck&&move.secondaryStrikeTimes!=null&&step<move.secondaryStrikeTimes.Length&&move.secondaryStrikeTimes[step]>0&&AttackElapsed>=move.secondaryStrikeTimes[step]){secondStruck=true;Strike();}
            if(queued&&Time.time>queuedUntil)queued=false;
            if(queued&&!SingleAttack&&Time.time>=ComboLinkTime){Begin(step+1);return;}
            if(Time.time>endsAt+ComboGrace)EndAttack(true);
        }
        internal void GetFollowingSwordCut(out int next, out bool second, out float untilHit)
        {
            second = !secondStruck && DoubleCut;
            if (second)
            {
                next = step;
                untilHit = Mathf.Max(0f, started + SwordWindupSeconds + SwordCutSeconds - Time.time);
                return;
            }
            next = step + 1 < move.attacks.Length ? step + 1 : -1;
            untilHit = next < 0 ? 0f : Mathf.Max(0f, endsAt - Time.time) + .17f;
            if (next == move.attacks.Length - 1) untilHit += .22f / AttackSpeed;
        }

        void Strike()
        {
            if(motor)motor.CancelMeleeApproach();
            if(item.weaponCategory==InventoryWeapon.WeaponCategory.Axe)
                GameAudio.Play("AxeGround",transform.position,step==2?.9f:.55f,GameAudio.WeaponPitch(item));
            // 각 타격 직전에 최신 조준을 읽고, 판정과 이펙트에 같은 방향을 사용합니다.
            weapons.RefreshAimDirection();direction=weapons.AimDirection;
            if(motor)motor.FaceForAttack(direction);
            facingLockedUntil=Time.time+strikeFacingLock/AttackSpeed;
            var capsule=GetComponent<CapsuleCollider>();
            Vector3 origin=capsule?capsule.bounds.center:transform.position+Vector3.up;
            Color color=item.boneOrigin==InventoryWeapon.BoneOrigin.Humanoid?new Color(.65f,.20f,.25f,.55f):new Color(.50f,.82f,1,.55f);
            color=item.boneOrigin==InventoryWeapon.BoneOrigin.Humanoid?new Color(1f,.12f,.18f,.85f):new Color(.12f,.55f,1f,.85f);
            float reach=item.rangeDefined?item.meleeRange:move.reach;
            if(item.weaponCategory==InventoryWeapon.WeaponCategory.Bow||item.weaponCategory==InventoryWeapon.WeaponCategory.Boomerang)
            {
                bool boomerang=item.weaponCategory==InventoryWeapon.WeaponCategory.Boomerang;
                if(boomerang&&activeBoomerang)return;
                if (spiritBow && floatingBow) origin = floatingBow.ArrowOrigin;
                else if(!boomerang&&weapons.GetWeaponSocket(item))origin=weapons.GetWeaponSocket(item).position;
                if(boomerang&&inventory.EquippedVisual)origin=inventory.EquippedVisual.GetComponentInChildren<Renderer>().bounds.center;
                origin=weapons.SafeLaunchOrigin(origin);
                var shotDirection=weapons.GetProjectileDirection(origin);
                if(motor)motor.FaceForAttack(shotDirection);
                StrikePerformed?.Invoke(shotDirection, 0f);
                var shotFeedback=new BoneWeaponProjectile.ShotFeedback();
                var projectile=BoneWeaponProjectile.Launch(origin,shotDirection,transform,item,move,color,reach,boomerang?0:shotCharge,KarmaDamageMultiplier,shotFeedback);
                if(boomerang){activeBoomerang=projectile;inventory.SetHeldVisible(false);projectile.Returned+=()=>{if(inventory)inventory.SetHeldVisible(true);};}
                // 유물: 완충 사격을 세 갈래로, 부메랑을 두 자루로 늘립니다. 본 발사체와 별개로 날아갑니다.
                if(relics&&!boomerang&&shotCharge>=.99f&&relics.Has(RelicEffect.BowSplitShot,item.weaponCategory))
                {
                    float spread=relics.Value(RelicEffect.BowSplitShot,item.weaponCategory);
                    int level=relics.Level(RelicEffect.BowSplitShot);
                    for(int side=-level;side<=level;side++){if(side==0)continue;float angle=side*spread;
                        BoneWeaponProjectile.Launch(origin,Quaternion.Euler(0,angle,0)*shotDirection,transform,item,move,color,reach,shotCharge,KarmaDamageMultiplier,shotFeedback);
                    }
                }

            }
            else
            {
                StrikePerformed?.Invoke(direction, reach * BoneWeaponVfx.SizeFor(item));
                bool thrust=(item.weaponCategory==InventoryWeapon.WeaponCategory.Spear&&step==2)||item.weaponCategory==InventoryWeapon.WeaponCategory.Dagger;
                if(item.weaponCategory==InventoryWeapon.WeaponCategory.Dagger)
                    origin.y=weapons.ThrustHeight(origin,direction,reach*BoneWeaponVfx.SizeFor(item)*(step==2?1.35f:1));
                float power=item.weaponCategory==InventoryWeapon.WeaponCategory.Axe?(step==2?1.8f:step==1?1.3f:1):1;
                if(item.weaponCategory==InventoryWeapon.WeaponCategory.Spear&&step==2)
                    power=move.spearFlurryDamageMultiplier;
                var surface=item.strikeAccentPrefab&&item.strikeAccentPrefab.surfaceMaterial?item.strikeAccentPrefab.surfaceMaterial:move.effectMaterial;
                if (GuidedSword) power = step == 2 ? .45f : FinishingStep ? 1f : .70f;
                float relicPower=power*MeleeFinishBonus*KarmaDamageMultiplier;
                if(relicEffects.ReplaceStrike(item,move,step,origin,direction,reach*BoneWeaponVfx.SizeFor(item),relicPower,color)){weapons.NotifyRelicAttack();return;}
                BoneWeaponVfx effect;
                bool previousVisibility=BoneWeaponVfx.HideLegacyVisuals;
                try
                {
                    BoneWeaponVfx.HideLegacyVisuals=UsesSynthesizedComboVfx;
                    float scale = BoneWeaponVfx.SizeFor(item);
                    if (GuidedSword)
                    {
                        var cut = swordSpirit.Cut(direction, reach * scale, step, secondStruck);
                        effect = BoneWeaponVfx.SwordArc(cut.Sample(), color, surface, scale, FinishingStep, AttackSpeed);
                    }
                    else effect=BoneWeaponVfx.Strike(origin,direction,reach,item.weaponCategory,step,color,surface,scale,secondStruck);
                }
                finally{BoneWeaponVfx.HideLegacyVisuals=previousVisibility;}
                if (!PlayerSpiritVisual.TryDrawSword(this, item, effect.HitShape, PresentationStep, GuidedSword))
                {
                    if(UsesSynthesizedComboVfx)
                        Instantiate(synthesizedComboVfx).Initialize(effect.HitShape,effect.ImpactShape,origin,direction,color,item.weaponCategory,step,thrustCount);
                    if(synthesizedSurroundVfx&&item.weaponForm==InventoryWeapon.WeaponForm.Synthesized)
                        Instantiate(synthesizedSurroundVfx).InitializeSurround(effect.HitShape,effect.ImpactShape,origin,direction,item.weaponCategory,step,thrustCount);
                    if(!UsesSynthesizedComboVfx&&item.strikeAccentPrefab)
                    {
                        Instantiate(item.strikeAccentPrefab).Initialize(effect.HitShape,color);
                        if(effect.ImpactShape)Instantiate(item.strikeAccentPrefab).Initialize(effect.ImpactShape,color);
                    }
                }
                weapons.ApplyVisibleMelee(item,origin,effect.HitShape,!thrust,power,effect.ImpactShape);
                relicEffects.AfterStrike(item,move,step,origin,direction,reach*BoneWeaponVfx.SizeFor(item),relicPower,color,weapons.LastMeleeHit);
            }
        }
        void UpdateAttackAudio(bool flurry)
        {
            float lead=move.attackAudioLeadTimes!=null&&step<move.attackAudioLeadTimes.Length?Mathf.Max(0,move.attackAudioLeadTimes[step]):0;
            if(flurry)
            {
                while(thrustSounds<spearFinisherThreshold&&AttackElapsed>=Mathf.Max(0,move.strikeTimes[step]+thrustSounds*spearThrustInterval-lead))
                { thrustSounds++;GameAudio.WeaponAttack(item,PresentationStep,transform.position); }
            }
            else if(!attackSoundPlayed&&AttackElapsed>=Mathf.Max(0,move.strikeTimes[step]-lead))
            { attackSoundPlayed=true;GameAudio.WeaponAttack(item,PresentationStep,transform.position); }
            if(!secondarySoundPlayed&&move.secondaryStrikeTimes!=null&&step<move.secondaryStrikeTimes.Length&&move.secondaryStrikeTimes[step]>0&&AttackElapsed>=Mathf.Max(0,move.secondaryStrikeTimes[step]-lead))
            { secondarySoundPlayed=true;GameAudio.WeaponAttack(item,PresentationStep,transform.position); }
        }
        public void Cancel() { CancelHeavy(); EndAttack(false); }

        void EndAttack(bool completed)
        {
            if(motor)motor.CancelMeleeApproach();
            if (GuidedAxe && floatingAxe) floatingAxe.Release();
            spiritAxe = false;
            if (GuidedSword && swordSpirit)
            {
                if (completed) swordSpirit.ReleaseSword();
                else swordSpirit.StowSword();
            }
            chargeSound.Stop();
            bool restoreBowFacing=move&&move.bowDrawClip&&item&&item.weaponCategory==InventoryWeapon.WeaponCategory.Bow;
            facingLockedUntil=0;
            queued=false;queuedUntil=0;
            if(animator&&animator.isInitialized)animator.SetFloat(AttackSpeedParameter,1f);
            var bow=inventory&&inventory.EquippedVisual?inventory.EquippedVisual.GetComponent<EquippedBowString>():null;
            if(bow)bow.Draw=0;
            charging=false;ClearChargeVisual();spiritBow=false;
            bool active=step>=0,wasUpper=upperBodyAttack;step=-1;queued=false;item=null;move=null;upperBodyAttack=false;
            if(restoreBowFacing&&motor)motor.FaceForAttack(motor.Facing);
            if(active&&!wasUpper&&animator&&animator.isInitialized&&animator.isActiveAndEnabled)animator.CrossFadeInFixedTime("Base Layer.Locomotion",.12f,0);
        }
        public void CancelForDash()
        {
            if(RelicChannel&&!(health&&health.Dead))return;
            Cancel();
            int layer=animator?animator.GetLayerIndex(DaggerLayer):-1;
            if(layer>=0)animator.SetLayerWeight(layer,0);
        }
        void ClearChargeVisual()
        {
            // 발사 후 활은 같은 자리에 남고 화살·차징 효과만 정리합니다.
            if (floatingBow)
            {
                if (CanShowEquippedSpiritBow) floatingBow.Draw(weapons, swordSpirit.SwordCentre, 0f, false);
                else HideEquippedSpiritBow();
            }
            if(chargeArrow)Destroy(chargeArrow.gameObject);chargeArrow=null;
            if(chargeEffect)Destroy(chargeEffect.gameObject);chargeEffect=null;
            if(chargeSurround)Destroy(chargeSurround.gameObject);chargeSurround=null;nextChargeSurround=0;
        }
        void UpdateChargeVisual()
        {
            if (spiritBow)
            {
                UpdateEquippedSpiritBow(swordSpirit);
                if (floatingBow && floatingBow.gameObject.activeSelf) return;
            }
            if(!chargeArrow){var go=new GameObject("Charged bone arrow");chargeArrow=go.AddComponent<LineRenderer>();chargeArrow.sharedMaterial=move.bowChargeMaterial?move.bowChargeMaterial:move.effectMaterial;chargeArrow.positionCount=5;}
            var pos=weapons.SafeLaunchOrigin(weapons.GetWeaponSocket(item).position);
            var shotDirection=weapons.GetProjectileDirection(pos);var right=Vector3.Cross(Vector3.up,shotDirection).normalized;
            // 응축 장식은 합성 활에만 표시하고 발사·취소·무기 교체 때 함께 정리합니다.
            if(synthesizedSurroundVfx&&item.weaponForm==InventoryWeapon.WeaponForm.Synthesized&&Time.time>=nextChargeSurround)
            {
                if(!chargeSurround)chargeSurround=Instantiate(synthesizedSurroundVfx);
                chargeSurround.ShowChargeSurround(pos,shotDirection,ChargeAmount);nextChargeSurround=Time.time+.06f;
            }
            if(move.bowChargeVisual)
            {
                if(!chargeEffect)chargeEffect=Instantiate(move.bowChargeVisual);
                chargeEffect.transform.SetPositionAndRotation(pos,Quaternion.LookRotation(shotDirection));
                chargeEffect.Show(ChargeAmount,item.boneOrigin==InventoryWeapon.BoneOrigin.Humanoid,true);
            }
            float size=BoneWeaponVfx.SizeFor(item),length=Mathf.Lerp(.5f,1.1f,ChargeAmount)*size;
            var tip=pos+shotDirection*length;
            chargeArrow.SetPositions(new[]{pos-shotDirection*.3f,tip,tip-shotDirection*.25f+right*.16f,tip,tip-shotDirection*.25f-right*.16f});
            // 당기고 있는 화살도 밝게 표시해 발사 전후를 구분합니다.
            chargeArrow.startWidth=Mathf.Lerp(.12f,.23f,ChargeAmount)*size;chargeArrow.endWidth=.055f*size;
            var color=item.boneOrigin==InventoryWeapon.BoneOrigin.Humanoid?new Color(.8f,.16f,.24f,.85f):new Color(.4f,.85f,1,.85f);chargeArrow.startColor=chargeArrow.endColor=color;
            var bow=inventory.EquippedVisual?inventory.EquippedVisual.GetComponent<EquippedBowString>():null;if(bow)bow.Draw=ChargeAmount;
        }

        bool CanShowEquippedSpiritBow => isActiveAndEnabled && swordSpirit && swordSpirit.isActiveAndEnabled
            && !(potionUse && potionUse.IsHolding)
            && inventory && inventory.EquippedWeapon && inventory.EquippedWeapon.weaponCategory == InventoryWeapon.WeaponCategory.Bow
            && weapons && weapons.isActiveAndEnabled && !weapons.BambooShoving && motor && motor.isActiveAndEnabled
            && !motor.IsDashing && !motor.IsKnockedBack && !(health && health.Dead);

        internal void UpdateEquippedSpiritBow(PlayerSpiritVisual spirit)
        {
            swordSpirit = spirit;
            if (!CanShowEquippedSpiritBow) { HideEquippedSpiritBow(); return; }
            if (!floatingBow)
            {
                var arrow = spirit.ArrowVisual;
                if (!arrow && movesets != null)
                    foreach (var candidate in movesets)
                        if (candidate && candidate.category == InventoryWeapon.WeaponCategory.Bow)
                        { arrow = candidate.bowFlightVisual; break; }
                floatingBow = SpiritFloatingBow.Create(transform, arrow, spirit);
            }
            if (!floatingBow) return;
            if (!floatingBow.gameObject.activeSelf) floatingBow.gameObject.SetActive(true);
            // 대기와 공격이 같은 활을 공유해 발사·연사 때 모델이 다시 생성되지 않습니다.
            bool drawing = spiritBow && charging;
            floatingBow.Draw(weapons, spirit.SwordCentre, drawing ? ChargeAmount : 0f, drawing);
        }

        internal void HideEquippedSpiritBow()
        {
            if (floatingBow && floatingBow.gameObject.activeSelf) floatingBow.gameObject.SetActive(false);
        }
        void OnDisable(){Cancel();HideEquippedSpiritAxe();if(activeBoomerang)Destroy(activeBoomerang.gameObject);}
    }
}
