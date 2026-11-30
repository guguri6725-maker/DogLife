using System.Collections.Generic;
using UnityEngine;
namespace DogLife
{
    // 보행과 발 IK가 끝난 몸 표면에서 기운을 방출합니다. Hierarchy의 입자 시스템을 재사용합니다.
    [DefaultExecutionOrder(350)]
    public sealed class PlayerAttackAura : MonoBehaviour
    {
        public BasicWeaponCombat combat;
        public PlayerInventory inventory;
        public PlayerWeapons weapons;
        public CombatHealth health;
        public ShibaParticleAnimation bodyAnimation;
        public MeshFilter bodyMesh;
        public ParticleSystem bodyMist;
        public Color auraColor = new Color(1f,.78f,.37f,.65f);
        [Range(.1f,1f)] public float releaseDuration=.28f;
        [Range(10,200)] public int releaseParticles=70;
        [Range(0,100)] public float chargeParticlesPerSecond=38;
        float remaining, emissionCarry;
        int pendingBurst;
        Vector3 direction;
        Vector3[] vertices,normals;
        int[] surface;
        readonly List<Vector4> bones=new List<Vector4>();
        readonly List<Vector4> weights=new List<Vector4>();
        void OnEnable(){if(combat)combat.StrikePerformed+=OnStrike;}
        void OnDisable(){if(combat)combat.StrikePerformed-=OnStrike;Clear();}
        void Clear()
        {
            remaining=0;pendingBurst=0;emissionCarry=0;
            if(bodyMist)bodyMist.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
        }
        void OnStrike(Vector3 aim,float reach)
        {
            var item=inventory?inventory.EquippedWeapon:null;
            if(!item||(item.weaponCategory!=InventoryWeapon.WeaponCategory.Sword&&item.weaponCategory!=InventoryWeapon.WeaponCategory.Bow))return;
            direction=aim.normalized;remaining=releaseDuration;pendingBurst=releaseParticles;
        }
        void LateUpdate()
        {
            if(!combat||!inventory||!bodyMist||!bodyMesh||(health&&health.Dead)){Clear();return;}
            var item=inventory.EquippedWeapon;
            if(!item||(item.weaponCategory!=InventoryWeapon.WeaponCategory.Sword&&item.weaponCategory!=InventoryWeapon.WeaponCategory.Bow)){Clear();return;}
            bool charge=item.weaponCategory==InventoryWeapon.WeaponCategory.Bow&&combat.IsCharging;
            if(charge&&weapons)direction=weapons.AimDirection.normalized;
            float strength=charge?Mathf.Lerp(.2f,.55f,combat.ChargeAmount):Mathf.Clamp01(remaining/releaseDuration);
            if(pendingBurst>0){EmitBody(pendingBurst,1);pendingBurst=0;}
            // 입자율을 누적해 프레임 속도에 따라 밀도가 달라지지 않게 합니다.
            emissionCarry+=(charge?chargeParticlesPerSecond:remaining>0?80f:0)*Time.deltaTime;
            int count=Mathf.FloorToInt(emissionCarry);emissionCarry-=count;
            if(count>0)EmitBody(Mathf.Min(count,100),strength);
            remaining=Mathf.Max(0,remaining-Time.deltaTime);
        }
        void EmitBody(int count,float strength)
        {
            if(!bodyMist||!bodyMesh||!bodyMesh.sharedMesh)return;
            if(vertices==null)
            {
                var mesh=bodyMesh.sharedMesh;
                vertices=mesh.vertices;normals=mesh.normals;surface=mesh.GetTriangles(0);
                mesh.GetUVs(1,bones);mesh.GetUVs(2,weights);
            }
            if(surface.Length==0)return;
            if(!bodyMist.isPlaying)bodyMist.Play();
            for(int i=0;i<count;i++)
            {
                int index=surface[Random.Range(0,surface.Length)];
                var p=vertices[index];var n=normals[index];
                if(bodyAnimation&&index<bones.Count&&index<weights.Count)
                    bodyAnimation.SampleAuraSurface(ref p,ref n,bones[index],weights[index]);
                p=bodyMesh.transform.TransformPoint(p);
                n=bodyMesh.transform.TransformDirection(n).normalized;
                // 얇은 안개가 털에서 떨어져 나와 위와 바깥쪽으로 흐릅니다.
                var color=auraColor;color.a*=Mathf.Lerp(.2f,.42f,strength);
                bodyMist.Emit(new ParticleSystem.EmitParams{
                    position=p+n*.018f,velocity=n*Random.Range(.18f,.45f)+Vector3.up*Random.Range(.25f,.6f)+direction*strength*.18f,
                    startSize=Random.Range(.16f,.32f),startLifetime=Random.Range(.28f,.55f),
                    rotation=Random.Range(-25f,25f),startColor=color
                },1);
            }
        }
    }
}
