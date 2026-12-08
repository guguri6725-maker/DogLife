using UnityEngine;

namespace DogLife
{
    public sealed partial class ShibaParticleAnimation
    {
        bool bambooShoving;
        float shoveAge, shoveWindup, shoveStrike, shoveRecovery;
        readonly Vector3[] shovePaws = new Vector3[4], shoveToes = new Vector3[4];
        readonly Quaternion[] shoveAnkles = new Quaternion[4];
        public bool IsBambooShoving => bambooShoving;
        internal void SetBambooShovePose(float age, float windup, float strike, float recover)
        { bambooShoving = true; shoveAge = age; shoveWindup = windup; shoveStrike = strike; shoveRecovery = recover; }
        internal void ClearBambooShovePose() { bambooShoving = false; }
        void ApplyBambooShovePose()
        {
            if (!bambooShoving || dying) return;
            float end = shoveWindup + shoveStrike + shoveRecovery;
            float brace = CastRamp(shoveAge, 0, shoveWindup * .65f)
                * (1 - CastRamp(shoveAge, shoveWindup, shoveWindup + shoveStrike));
            float thrust = CastPulse(shoveAge, shoveWindup, shoveWindup + .07f,
                shoveWindup + shoveStrike * .7f, end);
            for (int leg = 0; leg < 4; leg++)
            {
                shovePaws[leg] = Joint(Legs[leg, 3]);
                shoveToes[leg] = shovePaws[leg] - Joint(Legs[leg, 2]);
                shoveAnkles[leg] = skin[Legs[leg, 2]].rotation;
            }
            // 몸을 찌그러뜨리지 않고 골격을 뒤로 실었다가 앞으로 내밉니다. 보행 위에도 섞입니다.
            var shift = Matrix4x4.Translate(new Vector3(0, -.14f * brace - .04f * thrust, -.11f * brace + .14f * thrust));
            var lean = Around(new Vector3(0, .62f, -.1f), Quaternion.Euler(6 * brace + 7 * thrust, 0, 0));
            for (int i = 0; i < skin.Length; i++) skin[i] = shift * lean * skin[i];
            var look = Around(Joint(6), Quaternion.Euler(-6 * brace - 4 * thrust, 0, 0));
            skin[6] = look * skin[6]; skin[7] = look * skin[7];
            for (int leg = 0; leg < 4; leg++)
            {
                int upper = Legs[leg, 0], lower = Legs[leg, 1], ankle = Legs[leg, 2], toe = Legs[leg, 3];
                float spread = (leg % 2 == 0 ? 1 : -1) * (leg < 2 ? .055f : .025f) * brace;
                float step = leg < 2 ? .13f * thrust : 0;
                var target = shovePaws[leg] + new Vector3(spread, 0, step) - shoveToes[leg];
                SolveLeg(upper, lower, ankle, toe, target - Joint(ankle), Vector3.up, 0);
                var keep = Around(Joint(ankle), shoveAnkles[leg] * Quaternion.Inverse(skin[ankle].rotation));
                skin[ankle] = keep * skin[ankle]; skin[toe] = keep * skin[toe];
            }
        }
    }
}
