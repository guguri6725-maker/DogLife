using System.Collections.Generic;
using UnityEngine;
namespace DogLife
{
    // 기본 근접 공격과 조준. 기존 무기 장착/발사/차지 입력은 제거했습니다.
    public sealed class PlayerWeapons : MonoBehaviour
    {
        public Transform weaponSocket;
        public Transform leftWeaponSocket;
        public Transform GetWeaponSocket(InventoryWeapon item)=>item&&item.weaponCategory==InventoryWeapon.WeaponCategory.Bow&&leftWeaponSocket?leftWeaponSocket:weaponSocket;
        public Camera aimCamera;
        [Tooltip("화면 중앙 십자 조준점과 투사체·근접 공격 방향을 맞춥니다.")]
        public bool screenCenterAim;
        public bool readInput = true;
        public Vector3 AimDirection { get; private set; } = Vector3.forward;
        public Vector3 AimPoint { get; private set; }
        [SerializeField] private float aimDistance=100f;
        bool hasAimPoint;
        readonly RaycastHit[] aimHits=new RaycastHit[64];
        public Ray WeaponAimRay
        {
            get
            {
                if (!aimCamera) return new Ray(transform.position + Vector3.up, AimDirection);
                // 중앙 조준점을 쓰는 씬은 실제 렌더링된 카메라 중심을 함께 사용합니다.
                if (screenCenterAim) return aimCamera.ViewportPointToRay(new Vector3(.5f, .5f, 0));
                var control = aimCamera.GetComponent<PlayerCamera>();
                return control && control.enabled ? control.WeaponAimRay
                    : aimCamera.ViewportPointToRay(new Vector3(.5f, .5f, 0));
            }
        }
        readonly Collider[] meleeHits=new Collider[64];
        readonly HashSet<CombatHealth> meleeDamaged=new HashSet<CombatHealth>();
        // 주 궤적의 좌표와 두께를 판정에서도 공유합니다. 잔상/파편은 피해를 주지 않습니다.
        public bool LastMeleeHit { get; private set; }
        public CombatHealth LastMeleeTarget { get; private set; }
        // 움직이는 도끼날은 여러 프레임을 검사하되 한 타격당 같은 적을 한 번만 맞힙니다.
        internal void BeginSweptMelee()
        { LastMeleeHit = false; LastMeleeTarget = null; meleeDamaged.Clear(); }
        internal void ApplySweptMelee(InventoryWeapon weapon, Vector3 origin, Vector3 a, Vector3 b, float radius, float power)
            => DamageSegment(weapon, origin, a, b, radius, power);
        public void NotifyRelicAttack()=>Attacked?.Invoke();
        public void ApplyVisibleMelee(InventoryWeapon equipped,Vector3 origin,LineRenderer shape,bool sweep,float damageScale,LineRenderer impact=null)
        {
            LastMeleeHit=false;LastMeleeTarget=null;meleeDamaged.Clear();
            var spiritRibbon=shape.GetComponentInChildren<SpiritSwordRibbon>();
            for(int i=1;i<shape.positionCount;i++)
            {
                Vector3 a=shape.GetPosition(i-1),b=shape.GetPosition(i);
                float u=(i-.5f)/(shape.positionCount-1);
                float radius=Mathf.Max(.015f,shape.widthCurve.Evaluate(u)*shape.widthMultiplier*.5f);
                float innerRadius=radius;
                // 영혼 검은 실제로 보이는 확장 곡선·폭을 사용합니다. 다른 무기는 기존 판정입니다.
                if(spiritRibbon)spiritRibbon.GetHitSegment(i,out a,out b,out radius);
                DamageSegment(equipped,origin,a,b,radius,damageScale);
                // 가까운 부채꼴은 기존 두께를 유지해 뒤쪽까지 판정이 커지는 것을 막습니다.
                if(sweep)DamageSegment(equipped,origin,origin,b,innerRadius,damageScale);
            }
            if(impact)
            {
                Vector3 center=Vector3.zero;
                for(int i=0;i<impact.positionCount-1;i++)center+=impact.GetPosition(i);
                center/=impact.positionCount-1;
                for(int i=1;i<impact.positionCount;i++)
                    DamageSegment(equipped,origin,center,impact.GetPosition(i),impact.widthMultiplier*.5f,damageScale);
            }
            Attacked?.Invoke();
        }
        void DamageSegment(InventoryWeapon equipped,Vector3 origin,Vector3 a,Vector3 b,float radius,float power)
        {
            int count=Physics.OverlapCapsuleNonAlloc(a,b,radius,meleeHits,~0,QueryTriggerInteraction.Collide);
            var hits=count==meleeHits.Length?Physics.OverlapCapsule(a,b,radius,~0,QueryTriggerInteraction.Collide):meleeHits;
            if(hits!=meleeHits)count=hits.Length;
            for(int i=0;i<count;i++)
            {
                if(!MonsterHurtbox.Accepts(hits[i]))continue;
                var target=hits[i].GetComponentInParent<CombatHealth>();
                if(!ValleyNetworkRules.CanHit(target,this)||meleeDamaged.Contains(target))continue;
                Vector3 segment=b-a;
                float t=segment.sqrMagnitude>.0001f?Mathf.Clamp01(Vector3.Dot(hits[i].bounds.center-a,segment)/segment.sqrMagnitude):0;
                Vector3 closest=a+segment*t;
                Vector3 point=hits[i].ClosestPoint(closest);
                if((point-closest).sqrMagnitude<.000001f)point=hits[i].ClosestPoint(origin);
                Vector3 delta=point-origin;
                // 파괴 가능한 장애물 자신은 시야를 가리는 벽으로 처리하지 않습니다.
                if(delta.sqrMagnitude>.0001f&&Physics.Raycast(origin,delta.normalized,out var obstruction,delta.magnitude,1<<8,QueryTriggerInteraction.Ignore)
                    &&obstruction.collider.GetComponentInParent<CombatHealth>()!=target)continue;
                meleeDamaged.Add(target);
                Color tint=equipped.boneOrigin==InventoryWeapon.BoneOrigin.Humanoid?new Color(.8f,.24f,.3f,1):new Color(.5f,.85f,1,1);
                float feedbackPower=attackCombo&&attackCombo.MeleeFinisher&&equipped.weaponCategory!=InventoryWeapon.WeaponCategory.Spear?Mathf.Max(1.5f,power):power;
                bool finisher=attackCombo&&attackCombo.MeleeFinisher;
                float relicBonus=relics?relics.DamageMultiplier(equipped.weaponCategory,equipped.weaponForm==InventoryWeapon.WeaponForm.Synthesized,finisher,DarkFactor):1f;
                // 일반형·합성형 모두 공통 적중 효과를 한 번만 재생합니다.
                if(CombatFeedback.DealDamage(target,equipped.damage*power*(attackCombo?attackCombo.MeleeFinishBonus*attackCombo.KarmaDamageMultiplier:1)*relicBonus,point,point-origin,feedbackPower,transform,tint,emphasized:finisher,numberGroup:attackCombo?attackCombo.DamageNumberGroup:0,hitSlow:!attackCombo||attackCombo.AllowsMeleeHitSlow,lightMeleeHit:attackCombo&&attackCombo.LightMeleeHitSlow,weapon:equipped))
                {
                    LastMeleeHit=true;LastMeleeTarget=target;
                    // 유효한 근접 명중만 경직과 보스 무력화에 기여합니다.
                    var response=target.GetComponent<CombatFeedback>();
                    if(response&&attackCombo)response.ApplyMeleeAdvantage(equipped.weaponCategory,attackCombo.MeleeFinisher,attackCombo.MeleePoise);
                    GameAudio.WeaponHit(equipped,point);
                    if(target.Dead){var karma=GetComponent<PlayerKarma>();if(karma)karma.RecordDefeat(target,equipped);}
                }
            }
        }
        public event System.Action Attacked;
        PlayerMotor motor;
        ValleySplitBlades splitBlades;
        [SerializeField] ValleyWhirlwindPreview whirlwindPreview;
        [SerializeField] ValleyBarkAnimationPreview barkSkill;
        [SerializeField] ValleyFurySkill furySkill;
        [SerializeField] ValleyBambooCageSkill bambooCageSkill;
        [SerializeField] ValleyBambooShove bambooShove;
        [SerializeField] ValleyAxeHook axeHook;
        internal bool BambooShoving => bambooShove && bambooShove.IsBusy;
        // 소환 예고 동안만 기본 공격을 막고, 소환체가 달리기 시작하면 다시 공격할 수 있습니다.
        internal bool SkillCasting => (barkSkill && barkSkill.IsCasting) || BambooShoving || (axeHook && axeHook.IsCasting)
            || (splitBlades && splitBlades.IsPreparing);
        ValleyPotionUse potionUse;
        BasicWeaponCombat attackCombo;
        PlayerInventory inventory;
        RelicLoadout relics;
        PlayerKarma karma;
        void Awake() { motor = GetComponent<PlayerMotor>(); potionUse = GetComponent<ValleyPotionUse>(); attackCombo = GetComponent<BasicWeaponCombat>(); inventory=GetComponent<PlayerInventory>(); relics=RelicLoadout.Get(gameObject); karma=GetComponent<PlayerKarma>(); }
        // 어둠에 가까울수록 1에 가까워집니다. 카르마 전용 유물 판정에 씁니다.
        float DarkFactor=>karma?Mathf.Clamp01(-karma.Value/karma.Maximum):0;
        // 도끼 충격파·단검 환영처럼 본 타격과 분리된 추가 판정에 씁니다.
        public void ApplyRelicBurst(InventoryWeapon equipped,Vector3 origin,float radius,float damageScale,Color tint)
        {
            foreach(var hit in Physics.OverlapSphere(origin,radius,~0,QueryTriggerInteraction.Collide))
            {
                if(!MonsterHurtbox.Accepts(hit))continue;
                var target=hit.GetComponentInParent<CombatHealth>();
                if(!target||target.player)continue;
                var point=hit.ClosestPoint(origin);var delta=point-origin;if(delta.sqrMagnitude<.0001f)delta=Vector3.up;
                if(CombatFeedback.DealDamage(target,equipped.damage*damageScale,point,delta,damageScale,transform,tint))
                {
                    GameAudio.WeaponHit(equipped,point);
                    if(target.Dead&&karma)karma.RecordDefeat(target,equipped);
                }
            }
        }
        void Start()
        {
            splitBlades = GetComponent<ValleySplitBlades>();
            if (!aimCamera && ValleyNetworkRules.Local(this)) aimCamera = Camera.main;
        }
        void Update()
        {
            if (!ValleyNetworkRules.Local(this)) return;
            if (SkillWindow.BlocksGameplayInput || ValleyItemPickup.BlocksAttackFor(this) || !readInput || Cursor.lockState != CursorLockMode.Locked)
            {if(attackCombo&&attackCombo.IsCharging){var net=ValleyNetworkRules.Actor(this);if(net)net.Request(ValleyNetworkActor.Command.Cancel);attackCombo.Cancel();}return;}
            if (!attackCombo) attackCombo = GetComponent<BasicWeaponCombat>();
            RefreshAimDirection();
            // 씬의 임시 Q 포획 입력을 먼저 소비해 소환·기본 공격과 겹치지 않게 합니다.
            if (axeHook && axeHook.HandleInput()) return;
            // 밀치기 준비/회수 중에는 기본 공격과 다른 스킬 입력을 겹치지 않습니다.
            if (bambooShove && bambooShove.HandleInput()) return;
            // 대나무 배치 중 확정·취소 클릭과 Q는 다른 스킬이나 기본 공격에 전달하지 않습니다.
            if (bambooCageSkill && bambooCageSkill.HandleInput()) return;
            // 분풀이는 몸의 이동과 후속 공격을 잠그지 않는 장착형 강화 스킬입니다.
            if (furySkill && furySkill.HandleInput()) return;
            // 로비에서 선택한 짖음 키를 먼저 처리하고 시전 중에는 기본 공격을 잠급니다.
            if (barkSkill && barkSkill.HandleInput()) return;
            // 물약을 들고 있을 때 좌클릭은 마시기만 처리하고 무기 공격을 함께 내보내지 않습니다.
            if (potionUse && potionUse.IsHolding) return;
            // 휠윈드 승인 대기·회전 중에는 기본 공격이나 소환 박치기를 겹쳐 쓰지 않습니다.
            if (whirlwindPreview && whirlwindPreview.HandleInput()) return;
            if (splitBlades && splitBlades.HandleInput()) return;
            if (attackCombo && attackCombo.Ready && Input.GetMouseButtonDown(0)) attackCombo.PressAttack();
            if(attackCombo&&Input.GetMouseButtonUp(0))attackCombo.ReleaseAttack();
        }
        void OnDisable() { if (attackCombo) attackCombo.Cancel(); }
        void OnApplicationFocus(bool focused)
        {
            if (focused || !ValleyNetworkRules.Local(this) || !attackCombo || !(attackCombo.IsCharging || attackCombo.RelicChannel)) return;
            // 창 전환으로 놓친 마우스 해제가 방장에게 충전 상태로 남지 않게 취소도 전달합니다.
            var net = ValleyNetworkRules.Actor(this);
            if (net) net.Request(ValleyNetworkActor.Command.Cancel);
            attackCombo.Cancel();
        }
        internal void RefreshAimDirection()
        {
            if(readInput&&aimCamera)
            {
                var ray=WeaponAimRay;
                var target=ray.GetPoint(aimDistance);
                int count=Physics.RaycastNonAlloc(ray,aimHits,aimDistance,~0,QueryTriggerInteraction.Collide);
                // 포화 시에는 전체 결과를 사용해 가까운 벽/적을 놓치지 않습니다.
                var hits=count==aimHits.Length?Physics.RaycastAll(ray,aimDistance,~0,QueryTriggerInteraction.Collide):aimHits;
                if(hits!=aimHits)count=hits.Length;
                float nearest=float.PositiveInfinity;
                for(int i=0;i<count;i++)
                {
                    var hit=hits[i];
                    if(hit.distance>=nearest||IgnoreAimCollider(hit.collider))continue;
                    nearest=hit.distance;target=hit.point;
                }
                AimAt(target);
            }
        }
        bool IgnoreAimCollider(Collider col)=>!MonsterHurtbox.Accepts(col)||col.transform.IsChildOf(transform)||(aimCamera&&col.transform.IsChildOf(aimCamera.transform));
        public Vector3 GetProjectileDirection(Vector3 origin)
        {
            RefreshAimDirection();
            var rayForward=WeaponAimRay.direction;
            var delta=hasAimPoint?AimPoint-origin:rayForward;
            // A wall between the shoulder camera and the player must not turn a shot backwards.
            if(delta.sqrMagnitude<.001f||Vector3.Dot(delta,rayForward)<=0)return rayForward.normalized;
            return delta.normalized;
        }
        public Vector3 SafeLaunchOrigin(Vector3 desired)
        {
            var capsule=GetComponent<CapsuleCollider>();var center=capsule?capsule.bounds.center:transform.position+Vector3.up;
            var delta=desired-center;if(delta.sqrMagnitude<.0001f)return desired;
            var hits=Physics.SphereCastAll(center,.13f,delta.normalized,delta.magnitude,~0,QueryTriggerInteraction.Collide);
            System.Array.Sort(hits,(a,b)=>a.distance.CompareTo(b.distance));
            foreach(var hit in hits)if(!IgnoreAimCollider(hit.collider))return center+delta.normalized*Mathf.Max(0,hit.distance-.02f);
            return desired;
        }
        public void AimAt(Vector3 point)
        {
            AimPoint=point;hasAimPoint=true;
            var direction = Vector3.ProjectOnPlane(point - transform.position, Vector3.up);
            if(aimCamera)
            {
                var view=Vector3.ProjectOnPlane(WeaponAimRay.direction,Vector3.up).normalized;
                // 어깨 시점의 좌우 차이를 보정하되, 발밑·등 뒤의 벽 때문에 검이 뒤로 꺾이지 않게 합니다.
                bool forwardTarget=direction.sqrMagnitude>.04f&&Vector3.Dot(direction.normalized,view)>.2f;
                if(view.sqrMagnitude>.01f&&(!screenCenterAim||!forwardTarget))direction=view;
            }
            if (direction.sqrMagnitude < .001f) return;
            AimDirection = direction.normalized;
            if (motor && !motor.UsesValleyControls) motor.Face(AimDirection);
        }
        public float ThrustHeight(Vector3 origin,Vector3 forward,float reach)
        {
            int count=Physics.OverlapSphereNonAlloc(origin,reach,meleeHits,~0,QueryTriggerInteraction.Collide);
            float nearest=float.PositiveInfinity,height=origin.y;
            for(int i=0;i<count;i++)
            {
                var c=meleeHits[i];if(!MonsterHurtbox.Accepts(c))continue;var health=c.GetComponentInParent<CombatHealth>();
                if(!health||health.player||health.Dead)continue;
                Vector3 delta=c.bounds.center-origin;float along=Vector3.Dot(delta,forward);
                Vector3 side=Vector3.ProjectOnPlane(delta,Vector3.up)-forward*along;
                float width=Mathf.Max(c.bounds.extents.x,c.bounds.extents.z);
                if(along<0||along>reach+width||side.magnitude>width+.12f||along>=nearest)continue;
                if(Physics.Raycast(origin,delta.normalized,delta.magnitude,1<<8,QueryTriggerInteraction.Ignore))continue;
                nearest=along;height=Mathf.Clamp(c.bounds.center.y,origin.y-.8f,origin.y+.3f);
            }
            return height;
        }
        public void ApplyBasicMelee(InventoryWeapon equipped, Vector3 origin, Vector3 forward, float reach, float minimumDot,float damageScale=1f)
        {
            var damaged=new HashSet<CombatHealth>();
            foreach(var hit in Physics.OverlapSphere(origin,reach,~0,QueryTriggerInteraction.Collide))
            {
                if(!MonsterHurtbox.Accepts(hit))continue;
                var target=hit.GetComponentInParent<CombatHealth>();
                if(!ValleyNetworkRules.CanHit(target,this)||!damaged.Add(target))continue;
                var offset=target.transform.position-origin;
                if(Vector3.Dot(Vector3.ProjectOnPlane(offset,Vector3.up).normalized,forward)<minimumDot)continue;
                if(Physics.Raycast(origin,offset.normalized,offset.magnitude,1<<8))continue;
                bool wasAlive=!target.Dead;
                float amount = equipped.damage * damageScale; bool fullDamage = false;
                ValleyFurySkill.ScaleDamage(transform, target, ref amount, ref fullDamage);
                target.Damage(amount, fullDamage);
                if(wasAlive&&target.Dead){var karma=GetComponent<PlayerKarma>();if(karma)karma.RecordDefeat(target,equipped);}
            }
            Attacked?.Invoke();
        }
        // 플레이어와 적이 함께 사용하는 공통 발사체를 생성합니다.
        public static CombatProjectile SpawnProjectile(Vector3 origin, Vector3 direction, float speed, float damage, float range, float radius, Transform owner, bool hostile, Material material, Color color, GameObject prefab)
        {
            // Hierarchy에서 만든 발사체 프리팹을 런타임에 복제합니다.
            if (!prefab) { Debug.LogError("Projectile prefab is missing", owner); return null; }
            var go = Instantiate(prefab);
            go.name = hostile ? "Enemy projectile" : "Weapon projectile";
            go.transform.position = origin; go.transform.localScale = Vector3.one * radius * 2;
            var renderer = go.GetComponent<Renderer>(); renderer.sharedMaterial = material;
            var block = new MaterialPropertyBlock(); block.SetColor("_Color", color); renderer.SetPropertyBlock(block);
            var p = go.GetComponent<CombatProjectile>();
            p.direction = direction.normalized; p.speed = speed; p.damage = damage; p.range = range; p.radius = radius; p.owner = owner; p.hostile = hostile;
            return p;
        }
    }
}



