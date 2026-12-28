using UnityEngine;

namespace AsciiHero
{
    public partial class Game
    {
        readonly Mesh[] arms = new Mesh[12];
        const int ArmRings = 48, ArmSides = 12;
        // Amplitude of Yorick.wav sampled at 30 Hz for the jaw animation.
        static readonly float[] shout = new float[]
        {
            0.0163f,
            0.0214f,
            0.0260f,
            0.0699f,
            0.2642f,
            0.5059f,
            0.7034f,
            0.6731f,
            0.6562f,
            0.6611f,
            0.7506f,
            0.7458f,
            0.6175f,
            0.3997f,
            0.2252f,
            0.2719f,
            0.4847f,
            0.6757f,
            0.7217f,
            0.6421f,
            0.5948f,
            0.5094f,
            0.4032f,
            0.2273f,
            0.1081f,
            0.0494f,
            0.0292f,
            0.0203f,
            0.0155f,
            0.0162f,
            0.0168f,
            0.0129f,
            0.0065f,
            0.0025f,
            0.0051f,
            0.1529f,
            0.4160f,
            0.7071f,
            0.8500f,
            0.8795f,
            0.8707f,
            0.7249f,
            0.4725f,
            0.1996f,
            0.2045f,
            0.4500f,
            0.7599f,
            0.9429f,
            0.9893f,
            0.9916f,
            0.8666f,
            0.6669f,
            0.4814f,
            0.4743f,
            0.6166f,
            0.7528f,
            0.8374f,
            0.8264f,
            0.6914f,
            0.4276f,
            0.3033f,
            0.3822f,
            0.6107f,
            0.7107f,
            0.6606f,
            0.5072f,
            0.3016f,
            0.1462f,
            0.0579f,
            0.0294f,
            0.0202f,
            0.0162f,
            0.0679f,
            0.3121f,
            0.5874f,
            0.7917f,
            0.8129f,
            0.7416f,
            0.5741f,
            0.3214f,
            0.1227f,
            0.0364f,
            0.0287f,
            0.0249f,
            0.0219f,
            0.0176f,
            0.0159f,
            0.0144f,
            0.0116f,
            0.0110f,
            0.0114f,
            0.0220f,
            0.0505f,
            0.1358f,
            0.3526f,
            0.5910f,
            0.7764f,
            0.8232f,
            0.8219f,
            0.7667f,
            0.6379f,
            0.4753f,
            0.2787f,
            0.1375f,
            0.0379f,
            0.0250f,
            0.0287f,
            0.0274f,
            0.0232f,
            0.0438f,
            0.2114f,
            0.5228f,
            0.8250f,
            0.9426f,
            0.9028f,
            0.8816f,
            0.8535f,
            0.7393f,
            0.5045f,
            0.2639f,
            0.1158f,
            0.0468f,
            0.0310f,
            0.0229f,
            0.0203f,
            0.0159f,
            0.0111f,
            0.0074f,
            0.0052f,
            0.0032f,
            0.0019f,
            0.0021f,
            0.0021f,
            0.0019f,
            0.0011f,
            0.0005f,
            0.0000f,
            0.0000f,
            0.0000f,
            0.0000f,
            0.0000f,
            0.0000f,
            0.0000f,
            0.0000f
        };
        void InitArms()
        {
            foreach (var r in skullHead.GetComponentsInChildren<MeshRenderer>())
            {
                if (r.name == "piece" || r.name == "inside" && r.transform.IsChildOf(skullJaw))
                {
                    var mat = r.material;
                    mat.SetFloat("_Cull", 0);
                    mat.SetColor("_EmissionColor", r.transform.IsChildOf(skullJaw) ? new Color(.31f, .235f, .132f) : new Color(.064f, .052f, .033f));
                    if (r.name == "inside")
                        mat.SetColor("_Color", new Color(.69f, .62f, .47f));
                }

                if (r.name == "Mouth")
                    r.transform.localPosition -= Vector3.forward * .032f;
            }

            var bone = new Material(actorMats["BONE"]);
            bone.SetColor("_Color", new Color(.82f, .68f, .44f));
            bone.SetColor("_EmissionColor", new Color(.31f, .235f, .132f));
            var patch = MeshGen.Obj(MeshGen.Sphere(1, 32, 20), bone, skullJaw, new Vector3(0, -.496f, .72f) * .22f - skullJaw.localPosition, Quaternion.identity, false, "ChinLining");
            patch.transform.localScale = new Vector3(.244f, .094f, .098f) * .22f;
            var fill = new GameObject("YorickWarmFill").AddComponent<Light>();
            fill.transform.SetParent(orderRoot.transform, false);
            fill.transform.localPosition = new Vector3(-.26f, -.21f, .4f);
            fill.type = LightType.Point;
            fill.range = .84f;
            fill.color = new Color(1, .74f, .48f);
            fill.intensity = .11f;
            var gold = new Material(actorMats.Tint("GOLD", 0xffad29u));
            gold.SetColor("_EmissionColor", new Color(.78f, .36f, .023f));
            gold.SetFloat("_Cull", 0);
            var gem = skullHead.Find("Waystone");
            if (gem)
                gem.GetComponent<MeshRenderer>().material.SetColor("_EmissionColor", new Color(.026f, .37f, .59f));
            for (int j = 0; j < 12; j++)
            {
                var m = arms[j] = new Mesh
                {
                    name = "Yorick Gold " + j
                };
                WaveGold(j, 0);
                var faces = new int[ArmRings * ArmSides * 6];
                int o = 0;
                for (int k = 0; k < ArmRings; k++)
                    for (int l = 0; l < ArmSides; l++)
                    {
                        int a = k * ArmSides + l, b = k * ArmSides + (l + 1) % ArmSides;
                        faces[o++] = a;
                        faces[o++] = b;
                        faces[o++] = a + ArmSides;
                        faces[o++] = b;
                        faces[o++] = b + ArmSides;
                        faces[o++] = a + ArmSides;
                    }

                m.triangles = faces;
                m.RecalculateNormals();
                MeshGen.Obj(m, gold, orderRoot.transform, Vector3.zero, Quaternion.identity, false, m.name);
            }
        }

        void WaveGold(int j, float t)
        {
            int slot = j % 6;
            float sign = j < 6 ? 1 : -1;
            float a = (slot == 5 ? -49f : slot == 4 ? -29f : slot == 3 ? -8f : 57.5f - 23 * slot) * Mathf.Deg2Rad;
            Vector3 axis = new Vector3(sign * Mathf.Cos(a), Mathf.Sin(a), 0), side = new Vector3(-sign * Mathf.Sin(a), Mathf.Cos(a), 0);
            float phase = j * 2.47f;
            var pts = armPoints;
            var q = axis * .076f + Vector3.forward * .043f;
            float len = .078f + .096f * Mathf.Pow(Mathf.Cos(a), 2) + .005f * Mathf.Sin(phase);
            for (int k = 0; k <= ArmRings; k++)
            {
                float u = (float)k / ArmRings;
                float curl = (slot == 5 ? 1 : slot < 3 ? 1 : -1) * Mathf.Pow(u, 5) * 2.3f;
                float angle = .31f * Mathf.Sin(7.5f * u - 2.25f * t + j * .77f) + curl;
                var dir = (axis * Mathf.Cos(angle) + side * Mathf.Sin(angle) + Vector3.forward * (.24f + .32f * Mathf.Sin(t * 1.6f + phase + u * 6))).normalized;
                var v = Vector3.Cross(dir, Vector3.forward).normalized;
                var w = Vector3.Cross(dir, v);
                float rad = (.0118f * Mathf.Pow(1 - u, .82f) + .00085f) * (1 + .085f * Mathf.Cos(85 * u));
                for (int l = 0; l < ArmSides; l++)
                {
                    float phi = l * Mathf.PI * 2 / ArmSides;
                    pts[k * ArmSides + l] = q + rad * (v * Mathf.Cos(phi) + w * Mathf.Sin(phi));
                }

                q += dir * (len / ArmRings);
            }

            arms[j].vertices = pts;
            arms[j].RecalculateBounds();
            if (t > 0)
                arms[j].RecalculateNormals();
        }

        readonly Vector3[] armPoints = new Vector3[(ArmRings + 1) * ArmSides];
        GameObject orderRoot;
        void HideOrder()
        {
            if (orderRoot)
                orderRoot.SetActive(false);
            if (skullHead)
                skullHead.localPosition = Vector3.zero;
            skullAscii?.ResetOrderGrid();
        }

        void PoseYorick()
        {
            if (!orderRoot)
            {
                orderRoot = new GameObject("Yorick tentacles");
                orderRoot.transform.SetParent(skullRig.transform, false);
                InitArms();
            }

            orderRoot.SetActive(true);
            float t = chiefScene.lineT;
            int frame = Mathf.Clamp((int)(30 * t), 0, shout.Length - 1);
            skullCam.aspect = (float)Screen.width / Screen.height;
            float stress = shout[frame];
            skullJaw.localRotation = Quaternion.Euler(1 + 26 * stress, 0, 0);
            skullHead.localRotation = Quaternion.Euler(-2 - 4 * stress + 1.4f * Mathf.Sin(6 * t), 0, .87f * Mathf.Sin(4 * t));
            skullHead.localPosition = new Vector3(0, .011f, .023f * stress);
            skullCam.transform.localPosition = new Vector3(0, .01f, .65f);
            skullCam.transform.LookAt(SKULL_AT - Vector3.up * .071f);
            skullCam.fieldOfView = Mathf.SmoothStep(51.8f, 50.7f, t / 3.6f);
            for (int j = 0; j < 12; j++)
                WaveGold(j, t);
            var aa = skullAscii;
            aa.surfaceGlyphs = false;
            aa.bloom = 0;
            aa.exposure = 1.05f;
            orderRoot.transform.localRotation = skullHead.localRotation;
            orderRoot.transform.localPosition = skullHead.localPosition;
            aa.SetSize(Screen.width, Screen.height, Mathf.Max(3f, Screen.height / 195f));
            aa.FineGrid();
        }
    }
}
