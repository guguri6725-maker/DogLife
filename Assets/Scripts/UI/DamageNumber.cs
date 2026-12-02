using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

namespace DogLife
{
    // Hierarchy에서 제작한 프리팹을 재생하며, 피해 계산이나 판정에는 관여하지 않습니다.
    public sealed class DamageNumber : MonoBehaviour
    {
        public Text label;
        public RectTransform canvasRect;
        public Color normalColor, strongColor, statusColor;
        public float lifetime=.6f, rise=36;
        static readonly List<DamageNumber> active=new List<DamageNumber>();
        static DamageNumber campaignPrefab, valleyPrefab;
        bool valley;
        float Clock => valley ? Time.unscaledTime : Time.time;
        static int sequence;
        public static bool Visible=>PlayerPrefs.GetInt("DamageNumbers",1)!=0;
        CombatHealth victim;
        Vector3 point;
        float total,born,lastHit,offset;
        int group;
        bool strong,status;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics(){active.Clear();campaignPrefab=null;valleyPrefab=null;sequence=0;}
        public static int NextGroup(){return ++sequence;}
        public static void SetVisible(bool value)
        {
            PlayerPrefs.SetInt("DamageNumbers",value?1:0);PlayerPrefs.Save();
            if(!value)foreach(var n in active.ToArray())if(n)Destroy(n.gameObject);
        }
        public static void Show(CombatHealth target,float damage,Vector3 position,bool emphasized=false,int numberGroup=0,string message=null,bool playerHit=false)
        {
            if(!Application.isPlaying||!Visible||!target||(target.player&&!playerHit)||BossCinematicUI.Hidden||(string.IsNullOrEmpty(message)&&damage<=0))return;
            bool valleyScene = ValleyFusionRoomService.IsValleyScene(target.gameObject.scene.path);
            float now = valleyScene ? Time.unscaledTime : Time.time;
            bool isStatus=!string.IsNullOrEmpty(message);
            active.RemoveAll(n=>!n);
            foreach(var n in active)
            {
                if(n.victim!=target)continue;
                if(isStatus&&n.status)return;
                // 창 연타는 콤보 단위로 누적하고, 지속 피해는 짧은 간격의 타격만 묶습니다.
                if(!isStatus&&!n.status&&numberGroup!=0&&n.group==numberGroup&&now-n.lastHit<.4f&&now-n.born<2.5f)
                {n.total+=damage;n.lastHit=now;n.strong|=emphasized;n.Refresh();return;}
            }
            ref DamageNumber prefab = ref (valleyScene ? ref valleyPrefab : ref campaignPrefab);
            if (!prefab) prefab = Resources.Load<DamageNumber>(valleyScene ? "UI/ValleyDamageNumber" : "UI/DamageNumber");
            if(!prefab)return;
            if(active.Count>=24){var oldest=active[0];active.RemoveAt(0);if(oldest)Destroy(oldest.gameObject);}
            var item=Instantiate(prefab);item.victim=target;item.point=position;item.total=damage;item.group=numberGroup;
            item.valley=valleyScene;item.born=item.lastHit=now;item.strong=emphasized;item.status=isStatus;
            int nearby=0;foreach(var n in active)if(n.victim==target)nearby++;
            item.offset=(nearby%3-1)*(valleyScene ? 44 : 36);active.Add(item);
            if(isStatus)item.label.text=message;else item.Refresh();
        }
        void Refresh()
        {
            // 정수 피해는 깔끔하게, 소수 피해는 최대 두 자리까지 표시합니다.
            label.text=total.ToString("0.##",CultureInfo.InvariantCulture);
        }
        void LateUpdate()
        {
            float now=Clock;
            if(!Visible||now-lastHit>=lifetime||now-born>=3.1f){Destroy(gameObject);return;}
            var camera=Camera.main;
            if(!label||!canvasRect||!camera)return;
            var screen=camera.WorldToViewportPoint(point);
            label.enabled=screen.z>0&&screen.x>0&&screen.x<1&&screen.y>0&&screen.y<1&&!BossCinematicUI.Hidden&&!GameSettingsWindow.IsOpen;
            if(!label.enabled)return;
            // 명중 슬로 중에도 숫자는 또렷하게 튀어 오른 뒤 부드럽게 멈춥니다.
            float age=now-born;
            float fadeStart = valley ? .65f : .55f;
            float fade=Mathf.Clamp01((now-lastHit-lifetime*fadeStart)/(lifetime*(1-fadeStart)));
            var color=status?statusColor:strong?strongColor:normalColor;color.a*=(1-fade)*(group<0?.8f:1);label.color=color;
            var rect=label.rectTransform;
            float scale=status||group<0?.85f:strong?1.22f:1;
            if (!valley)
            {
                rect.anchoredPosition=new Vector2((screen.x-.5f)*canvasRect.rect.width+offset,(screen.y-.5f)*canvasRect.rect.height+42+rise*Mathf.Clamp01(age/lifetime));
                rect.localScale=Vector3.one*scale*(1+(strong?.1f:.035f)*(1-Mathf.Clamp01(age/.12f)));
                return;
            }
            float travel=1-Mathf.Pow(1-Mathf.Clamp01(age/lifetime),2);
            rect.anchoredPosition=new Vector2((screen.x-.5f)*canvasRect.rect.width+offset*(.65f+.35f*travel),(screen.y-.5f)*canvasRect.rect.height+42+rise*travel);
            float pop=age<.07f?Mathf.Lerp(.72f,1.18f,age/.07f):Mathf.Lerp(1.18f,1,Mathf.Clamp01((age-.07f)/.13f));
            rect.localScale=Vector3.one*scale*pop;
        }
        void OnDestroy(){active.Remove(this);}
    }
}
