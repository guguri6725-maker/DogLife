using UnityEngine;

namespace DogLife
{
    public sealed partial class ShibaParticleAnimation
    {
        bool axeHookCasting, axeHookReleased;
        float axeHookPrepare, axeHookReturn, axeHookRelease;
        readonly Vector3[] hookPaws = new Vector3[4], hookToes = new Vector3[4];
        readonly Quaternion[] hookAnkles = new Quaternion[4];
        internal bool IsAxeHookCasting => axeHookCasting;
        internal void SetAxeHookPose(float prepare, bool released, float returned, float release)
        { axeHookCasting = true; axeHookPrepare = prepare; axeHookReleased = released; axeHookReturn = returned; axeHookRelease = release; }
        internal void ClearAxeHookPose() { axeHookCasting = false; }
        void ApplyAxeHookPose()
        {
            if (!axeHookCasting || dying) return;
            float brace = Mathf.SmoothStep(0, 1, axeHookPrepare) * (1 - Mathf.SmoothStep(.55f, 1, axeHookReturn));
            float pull = axeHookReleased ? Mathf.Sin(Mathf.Clamp01(axeHookReturn / .65f) * Mathf.PI) : 0;
            float throwWeight = axeHookReleased && axeHookReturn == 0 ? Mathf.Sin(axeHookRelease * Mathf.PI) : 0;
            for (int leg = 0; leg < 4; leg++)
            {
                hookPaws[leg] = Joint(Legs[leg, 3]); hookToes[leg] = hookPaws[leg] - Joint(Legs[leg, 2]);
                hookAnkles[leg] = skin[Legs[leg, 2]].rotation;
            }
            // 네 발을 접지한 채 무게를 뒤로 싣습니다. 도끼를 손으로 잡는 인간형 자세는 만들지 않습니다.
            var shift = Matrix4x4.Translate(new Vector3(0, -.11f * brace, -.1f * brace - .12f * pull + .12f * throwWeight));
            var lean = Around(new Vector3(0, .62f, -.1f), Quaternion.Euler(-5 * brace - 8 * pull + 9 * throwWeight,
                -9 * brace + 13 * throwWeight, -2 * brace));
            for (int i = 0; i < skin.Length; i++) skin[i] = shift * lean * skin[i];
            for (int leg = 0; leg < 4; leg++)
            {
                int upper = Legs[leg, 0], lower = Legs[leg, 1], ankle = Legs[leg, 2], toe = Legs[leg, 3];
                float spread = (leg % 2 == 0 ? 1 : -1) * .035f * brace;
                var target = hookPaws[leg] + Vector3.right * spread - hookToes[leg];
                SolveLeg(upper, lower, ankle, toe, target - Joint(ankle), Vector3.up, 0);
                var keep = Around(Joint(ankle), hookAnkles[leg] * Quaternion.Inverse(skin[ankle].rotation));
                skin[ankle] = keep * skin[ankle]; skin[toe] = keep * skin[toe];
            }
        }
    }
}
