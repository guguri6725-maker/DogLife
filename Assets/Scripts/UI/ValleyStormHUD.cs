using UnityEngine;
using UnityEngine.UI;

namespace DogLife
{
    // UI 배치·폰트·참조는 프리팹에 보관하고 시간, 원의 위치, 위험 경고만 갱신합니다.
    public sealed class ValleyStormHUD : MonoBehaviour
    {
        public ValleyHUD hud;
        public Text status, warning, direction;
        public RawImage minimap, fullMap, vignette;
        Material miniMaterial, fullMaterial, vignetteMaterial;
        float danger;
        void Awake()
        {
            miniMaterial = Clone(minimap); fullMaterial = Clone(fullMap); vignetteMaterial = Clone(vignette);
        }
        static Material Clone(RawImage image)
        {
            if (!image || !image.material) return null;
            var material = new Material(image.material); image.material = material; return material;
        }
        void LateUpdate()
        {
            if (!hud || !ValleyNetworkRules.Local(hud)) return;
            var zone = ValleyStormZone.Instance;
            bool shown = zone && zone.isActiveAndEnabled;
            if (status) status.enabled = shown;
            if (minimap) minimap.enabled = shown;
            if (fullMap) fullMap.enabled = shown;
            if (!shown)
            {
                if (warning) warning.enabled = false; if (direction) direction.enabled = false;
                if (vignette) vignette.enabled = false; return;
            }
            var state = zone.Current;
            int seconds = Mathf.CeilToInt(Mathf.Max(0, state.remaining));
            string time = (seconds / 60).ToString("00") + ":" + (seconds % 60).ToString("00");
            if (status)
            {
                // 보스 체력바가 나타날 때만 그 아래로 이동해 이름과 겹치지 않습니다.
                float y = hud.bossGroup && hud.bossGroup.alpha > .01f ? -140 : -64;
                status.rectTransform.anchoredPosition = new Vector2(0, y);
                if (warning) warning.rectTransform.anchoredPosition = new Vector2(0, y - 36);
                if (direction) direction.rectTransform.anchoredPosition = new Vector2(-238, y - 36);
                status.text = !zone.ClockReady ? "플레이어 준비 중" : zone.Elapsed < 0 ? "전투 준비  " + time
                    : state.grace ? "자기장 시작까지  " + time : state.final ? "최종 안전지대 유지"
                    : "자기장 " + state.phase + "단계  ·  " + (state.shrinking ? "축소 중  " : "축소까지  ") + time;
                status.color = state.shrinking ? new Color(1, .80f, .47f) : new Color(.93f, .91f, .85f);
            }
            PaintMap(minimap, miniMaterial, state); PaintMap(fullMap, fullMaterial, state);
            bool outside = zone.ClockReady && zone.Elapsed >= 0 && !state.grace && hud.player && hud.playerHealth && !hud.playerHealth.Dead && state.Outside(hud.player.position);
            if (warning)
            {
                warning.enabled = outside;
                if (outside) warning.text = "자기장 피해  ·  안전지대 " + Mathf.CeilToInt(state.DistanceToSafety(hud.player.position)) + "m";
            }
            if (direction)
            {
                direction.enabled = outside;
                if (outside)
                {
                    var forward = hud.view ? hud.view.forward : Vector3.forward; forward.y = 0;
                    var target = state.center - hud.player.position; target.y = 0;
                    direction.rectTransform.localRotation = Quaternion.Euler(0, 0, -Vector3.SignedAngle(forward, target, Vector3.up));
                }
            }
            danger = Mathf.MoveTowards(danger, outside ? 1 : 0, Time.unscaledDeltaTime * 2);
            if (vignette) vignette.enabled = danger > .001f;
            if (vignetteMaterial) vignetteMaterial.SetFloat("_Strength", danger);
        }
        void PaintMap(RawImage image, Material material, ValleyStormZone.Snapshot state)
        {
            if (!image || !material || !hud.mapCamera) return;
            material.SetVector("_Current", Project(state.center, state.radius));
            material.SetVector("_Next", Project(state.nextCenter, state.nextRadius));
            material.SetFloat("_ShowNext", !state.final && state.nextRadius > 0 ? 1 : 0);
            material.SetFloat("_EdgeFeather", image == fullMap ? .025f : 0);
            Vector2 size = image.rectTransform.rect.size;
            material.SetVector("_MapSize", new Vector4(Mathf.Max(1, size.x), Mathf.Max(1, size.y), 0, 0));
        }
        Vector4 Project(Vector3 center, float radius)
        {
            var p = hud.mapCamera.WorldToViewportPoint(center);
            var right = hud.mapCamera.WorldToViewportPoint(center + hud.mapCamera.transform.right * radius);
            var up = hud.mapCamera.WorldToViewportPoint(center + hud.mapCamera.transform.up * radius);
            return new Vector4(p.x, p.y, Mathf.Abs(right.x - p.x), Mathf.Abs(up.y - p.y));
        }
        void OnDestroy()
        {
            if (miniMaterial) Destroy(miniMaterial); if (fullMaterial) Destroy(fullMaterial); if (vignetteMaterial) Destroy(vignetteMaterial);
        }
    }
}
