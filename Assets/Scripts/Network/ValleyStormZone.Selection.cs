using UnityEngine;

namespace DogLife
{
    public sealed partial class ValleyStormZone
    {
        [Header("무작위 안전지대 중심")]
        public Terrain placementTerrain;
        public LayerMask placementMask = (1 << 8) | 1;
        [Range(0, 45)] public float maximumCenterSlope = 32;
        [Range(0, .9f)] public float minimumCenterShift = .35f;
        readonly Vector3[] soloCenters = new Vector3[4];
        int soloPlanned;
        System.Random random;
        int PlannedCount => ValleyNetworkRules.Active ? (NetworkSpawned ? PlannedPhases : 0) : soloPlanned;
        Vector3 Center(int phase, Vector3 fallback) => phase >= PlannedCount ? fallback
            : ValleyNetworkRules.Active ? PhaseCenters[phase] : soloCenters[phase];

        // 다음 단계가 공개될 때 한 번만 추첨합니다. 클라이언트는 방장이 보낸 좌표를 그대로 사용합니다.
        void PreparePhases(float elapsed)
        {
            if (ValleyNetworkRules.Active && (!NetworkSpawned || !HasStateAuthority)) return;
            int needed = elapsed < graceSeconds ? 1 : Mathf.Clamp(1 + Mathf.FloorToInt((elapsed - graceSeconds) / (waitSeconds + shrinkSeconds)), 1, 4);
            while (PlannedCount < needed)
            {
                int phase = PlannedCount;
                Vector3 previous = phase == 0 ? (initialCenter ? initialCenter.position : transform.position) : Center(phase - 1, transform.position);
                float previousRadius = initialRadius;
                for (int i = 0; i < phase; i++) previousRadius = Radius(i, previousRadius);
                Vector3 chosen = ChooseCenter(previous, previousRadius - Radius(phase, previousRadius));
                if (ValleyNetworkRules.Active) { PhaseCenters.Set(phase, chosen); PlannedPhases = phase + 1; }
                else { soloCenters[phase] = chosen; soloPlanned = phase + 1; }
            }
        }

        Vector3 ChooseCenter(Vector3 previous, float maximumOffset)
        {
            if (maximumOffset < .01f) return previous;
            if (random == null) random = new System.Random(System.Guid.NewGuid().GetHashCode());
            // 원점으로 끌어당기지 않습니다. 허용 원판의 면적을 기준으로 무작위 방향·거리를 뽑습니다.
            float low = Mathf.Clamp(minimumCenterShift, 0, .9f);
            for (int attempt = 0; attempt < 96; attempt++)
            {
                float angle = (float)random.NextDouble() * Mathf.PI * 2;
                float distance = Mathf.Sqrt(Mathf.Lerp(low * low, .95f * .95f, (float)random.NextDouble())) * maximumOffset;
                Vector3 candidate = previous + new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * distance;
                if (UsableCenter(candidate)) return candidate;
            }
            // 좁은 지형에서 후보가 전부 막혔을 때만 이미 확보한 중심을 유지합니다.
            return previous;
        }

        bool UsableCenter(Vector3 point)
        {
            if (!placementTerrain || !placementTerrain.terrainData) return false;
            var data = placementTerrain.terrainData;
            Vector3 origin = placementTerrain.transform.position;
            float x = (point.x - origin.x) / data.size.x, z = (point.z - origin.z) / data.size.z;
            const float margin = 12;
            if (x < margin / data.size.x || x > 1 - margin / data.size.x || z < margin / data.size.z || z > 1 - margin / data.size.z) return false;
            if (data.GetSteepness(x, z) > maximumCenterSlope) return false;
            float height = placementTerrain.SampleHeight(point) + origin.y;
            // 중심 주변도 짧게 검사해 절벽 턱과 바위·나무 속을 피합니다. 추첨 시에만 실행합니다.
            for (int i = 0; i < 4; i++)
            {
                Vector3 offset = i < 2 ? Vector3.right * (i == 0 ? 4 : -4) : Vector3.forward * (i == 2 ? 4 : -4);
                float nearby = placementTerrain.SampleHeight(point + offset) + origin.y;
                if (Mathf.Abs(nearby - height) > 3.5f) return false;
            }
            return !Physics.CheckCapsule(new Vector3(point.x, height + .9f, point.z),
                new Vector3(point.x, height + 1.8f, point.z), .55f, placementMask, QueryTriggerInteraction.Ignore);
        }
    }
}
