using UnityEngine;

namespace AsciiHero
{
    public partial class Game
    {
        readonly Vector3[, ] kick = new Vector3[802, 9];
        bool kickLoaded;
        void EyeCamera()
        {
            if (!kickLoaded)
            {
                var clip = Resources.Load<TextAsset>("BossScene/Kick");
                using (var file = new System.IO.BinaryReader(new System.IO.MemoryStream(clip.bytes)))
                {
                    for (int frame = 0; frame < 802; frame++)
                        for (int bone = 0; bone < 9; bone++)
                            kick[frame, bone] = new Vector3(file.ReadSingle(), file.ReadSingle(), file.ReadSingle());
                }

                kickLoaded = true;
            }

            float i = Mathf.Clamp(RunFrame, 0, 81);
            var U = Vector3.up;
            var F = Vector3.right;
            var R = Vector3.back;
            Transform B(string nm) => hero.human.Bone(nm);
            float S(float a, float b) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(a, b, i));
            float framePos = i < 60 ? 600 + (i - 60) * 4 : i < 65 ? 600 + (i - 60) * 2 : 610 + (i - 65) * 4;
            // CMU 10_01, 120 Hz. Slow down the follow-through for five frames.
            int j = Mathf.FloorToInt(framePos);
            Vector3 joint(int k) => Vector3.Lerp(kick[j, k], kick[j + 1, k], framePos - j);
            Vector3 data(int k) => joint(k) - kick[600, 3];
            float w = S(28, 38);
            var impact = eye - F * .156f + U * .05f;
            var hip = impact + data(0) - U * .195f;
            var at = Vector3.Lerp(stone - F * (5.72f - .128f * i) + Vector3.forward * .15f, new Vector3(hip.x, stone.y, hip.z), w);
            hero.go.transform.SetPositionAndRotation(at, Quaternion.Euler(0, 90, 0));
            var root = B("root");
            root.position = Vector3.Lerp(root.position, hip, w);
            var spine = B("spine03");
            var slope = (data(6) - data(0)).normalized;
            spine.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(U, slope), w * .72f) * spine.rotation;
            foreach (string side in PortalLegs)
            {
                bool right = side == "R";
                var ankle = B("foot." + side);
                var goal = impact + data(right ? 3 : 1);
                float lift = S(49, 60) * (1 - S(60, 67));
                goal.y = stone.y + .09f + (joint(right ? 3 : 1).y - .081f) + .135f * (right ? lift : 0);
                if (right)
                    goal = Vector3.Lerp(goal, impact, Mathf.Clamp01(1 - Mathf.Abs(i - 60)));
                if (!right && i >= 55)
                    goal = impact + kick[600, 1] - kick[600, 3] - U * .145f;
                var knee = impact + data(right ? 4 : 2) - U * .195f;
                var thigh = B("upperleg01." + side);
                var shin = B("lowerleg01." + side);
                PortalLimb(thigh, shin, ankle, goal, knee - thigh.position + F * .08f, w);
                var down = right ? Mathf.Clamp((joint(3).y - joint(5).y) * 440, 0, 53) : 0;
                ankle.rotation = Quaternion.Slerp(ankle.rotation, Quaternion.AngleAxis(down, R) * Quaternion.Euler(0, 90, 0), w);
                var shoulder = B("upperarm01." + side);
                var elbow = B("lowerarm01." + side);
                var hand = B("wrist." + side);
                var d = right ? R : -R;
                var handpos = shoulder.position + d * .31f - U * .37f + F * (right ? -.18f : .34f) + (data(right ? 7 : 8) - data(0)) * .16f;
                PortalLimb(shoulder, elbow, hand, handpos, d * .45f - F, w);
            }

            if (hero.weapon)
            {
                var goal = (-F * .84f + U * .39f + R * .25f).normalized;
                var wrist = B("wrist.R");
                if (wrist)
                    wrist.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(hero.weapon.up, goal), w) * wrist.rotation;
            }

            float dt = Mathf.Max(0, i - 60) / 30f;
            if (stagedHead)
            {
                stagedHead.transform.position = stone + U * .17f + F * (dt * 5.2f) + U * (dt * 2.7f - 4.9f * dt * dt);
                stagedHead.transform.rotation = Quaternion.AngleAxis(dt * 610, R) * Quaternion.Euler(0, -90, 0);
            }

            float progress = S(0, 44);
            var aim = Vector3.Lerp(at, stone, Mathf.Lerp(.29f, .42f, progress)) + U * .85f;
            var cam = aim + R * Mathf.Lerp(5.35f, 3.35f, progress) + U * .3f + F * .52f;
            sceneCam.fieldOfView = 45;
            if (i >= 55)
            {
                aim = eye + U * .075f - F * .245f + F * dt * 2.6f;
                cam = aim + R * 1.72f + U * .235f - F * .43f;
                sceneCam.fieldOfView = 38;
                if (i >= 60)
                    aim += U * .049f * Mathf.Sin(2.6f * i) + F * .054f * Mathf.Sin(i * 1.7f);
            }

            sceneCam.transform.position = cam;
            sceneCam.transform.LookAt(aim);
            sceneCam.nearClipPlane = .045f;
            if (i >= 60)
                sceneCam.transform.Rotate(0, 0, Mathf.Sin(2.1f * i) * 4);
            heroLight.transform.position = at + U * 1.8f + R * .55f;
        }

        GameObject caveLights;
        void LightCave()
        {
            caveLights = new GameObject("Portal lights");
            var center = lastChief.p - Vector3.right * .57f;
            void Key(Vector3 delta, Color color, float power, float radius)
            {
                var l = new GameObject("CaveLight").AddComponent<Light>();
                l.transform.SetParent(caveLights.transform);
                l.transform.position = center + delta;
                l.type = LightType.Point;
                l.color = color;
                l.intensity = power;
                l.range = radius;
            }

            Key(new Vector3(-2.8f, 1.3f, 1.9f), new Color(1, .68f, .4f), 5.2f, 8f);
            Key(new Vector3(3.2f, 2.1f, 3.8f), new Color(.48f, .7f, 1), 10f, 10f);
            Key(new Vector3(-3.2f, 1.35f, 8.7f), new Color(.49f, .65f, 1), 30, 9);
            Key(new Vector3(4.5f, 1.45f, 9f), new Color(1, .64f, .33f), 42, 11);
            Key(new Vector3(.7f, 3.8f, -2.8f), new Color(.8f, .86f, 1), 4.3f, 8);
        }

        void ClearCave()
        {
            if (caveLights)
                Destroy(caveLights);
        }
    }
}
