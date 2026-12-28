using UnityEngine;
using System.Linq;
using System.Collections.Generic;

namespace AsciiHero
{
    public partial class Game
    {
        void Fly(int phase)
        {
            bool bat = phase == 3;
            if (flock == null)
            {
                string name = bat ? "Bat" : "Bird";
                using (var file = new System.IO.BinaryReader(new System.IO.MemoryStream(Resources.Load<TextAsset>("BossScene/" + name).bytes)))
                {
                    int count = file.ReadInt32(), n = file.ReadInt32();
                    var tri = new int[file.ReadInt32()];
                    for (int j = 0; j < tri.Length; j++)
                        tri[j] = file.ReadInt32();
                    flock = new GameObject[bat ? 7 : 5][];
                    for (int j = 0; j < flock.Length; j++)
                        flock[j] = new GameObject[count];
                    var mat = flightMaterial = new Material(mats["DARK"]);
                    mat.SetFloat("_Cull", 0);
                    mat.SetColor("_Color", bat ? new Color(.49f, .51f, .72f) : new Color(.095f, .089f, .106f));
                    if (bat)
                        mat.SetColor("_EmissionColor", new Color(.062f, .085f, .18f));
                    mat.SetFloat("_AsciiActor", 1);
                    mat.SetVector("_GlyphCell", new Vector4(.019f, .031f, 0, 0));
                    for (int k = 0; k < count; k++)
                    {
                        var p = new Vector3[n];
                        for (int j = 0; j < n; j++)
                            p[j] = new Vector3(file.ReadSingle(), file.ReadSingle(), file.ReadSingle());
                        var mesh = new Mesh
                        {
                            name = name + " Flight " + k
                        };
                        mesh.vertices = p;
                        mesh.triangles = tri;
                        mesh.RecalculateNormals();
                        MeshGen.AddGlyphUV(mesh, false);
                        var obj = new GameObject(name);
                        obj.transform.SetParent(flightRoot.transform, false);
                        obj.AddComponent<MeshFilter>().sharedMesh = mesh;
                        obj.AddComponent<MeshRenderer>().sharedMaterial = mat;
                        GlyphLayer.Build(obj, null, false, false);
                        obj.SetActive(false);
                        flock[0][k] = obj;
                        for (int j = 1; j < flock.Length; j++)
                            flock[j][k] = UnityEngine.Object.Instantiate(obj, flightRoot.transform);
                    }
                }
            }

            float t = meadowTime;
            for (int i = 0; i < flock.Length; i++)
            {
                var anim = flock[i];
                float s = i * 1.713f;
                float u = t * (bat ? 1.69f : .97f) + .13f * Mathf.Sin(3.2f * t + s) + i * .37f;
                int k = (int)(Mathf.Repeat(u, 1) * anim.Length) % anim.Length;
                for (int j = 0; j < anim.Length; j++)
                    if (j != k && anim[j].activeSelf)
                        anim[j].SetActive(false);
                var obj = anim[k];
                obj.SetActive(true);
                Vector3 At(float q)
                {
                    float z = -17.8f + 10.2f * q - 2.67f * i;
                    float d = 22f - 3.1f * q + 2.25f * (i % 3);
                    float y = 3.96f + .68f * Mathf.Sin(s) + .35f * q + .21f * Mathf.Sin(s + q * 2);
                    if (bat)
                    {
                        y += .69f * Mathf.Sin(4.5f * q + s);
                        d += 1.2f * Mathf.Cos(3 * q + s);
                        z += .85f * Mathf.Sin(q * 3.2f + s);
                    }

                    return pos + new Vector3(d, y, z);
                }

                obj.transform.SetPositionAndRotation(At(t), Quaternion.LookRotation(At(t + .03f) - At(t)) * Quaternion.Euler(0, 0, (bat ? 30 : 19) * Mathf.Sin(t * 2 + s)));
                obj.transform.localScale = Vector3.one * ((bat ? .69f : .94f) + .065f * (i % 3));
            }
        }

        GameObject[][] flock;
        GameObject flightRoot;
        Material flightMaterial;
        readonly List<(Foe actor, Vector3 position, Quaternion rotation, float heading)> walkers = new();
        readonly List<GameObject> offCamera = new();
        Transform hare;
        Transform[] hareJoints;
        Quaternion[] restPose;
        Vector3 hareStart, hareSeat;
        Quaternion hareHeading;
        bool hareActive;
        readonly List<(Renderer renderer, UnityEngine.Rendering.ShadowCastingMode mode)> silhouettes = new();
        void FrameTrees(StoryLocation meadow)
        {
            foreach (var r in meadow.root.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (r.bounds.SqrDistance(pos) > 43 * 43)
                    continue;
                var t = r.transform;
                if (t.name != "CrownShadow" && !(t.Find("Glyphs") && t.parent && (t.parent.Find("Crown") || t.name.EndsWith("_BARK") || t.name.EndsWith("_BIRCH"))))
                    continue;
                silhouettes.Add((r, r.shadowCastingMode));
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly;
            }
        }

        void OpenMeadow(StoryLocation meadow)
        {
            FrameTrees(meadow);
            hare = meadow.PortalHare();
            if (hare)
            {
                hareStart = hare.position;
                hareHeading = hare.rotation;
                hareActive = hare.gameObject.activeSelf;
                hareSeat = meadow.OnGround(pos.x + 3.46f, pos.z - 3.18f) - Vector3.up * .053f;
                hareJoints = hare.GetComponentsInChildren<Transform>().Where(t => t.name.StartsWith("Joint ") && int.TryParse(t.name.Substring(6), out _)).OrderBy(t => int.Parse(t.name.Substring(6))).ToArray();
                restPose = hareJoints.Select(t => t.localRotation).ToArray();
            }

            var shader = Resources.Load<Shader>("BossScene/MeadowSky");
            if (shader)
                ascii.portalSky = new Material(shader);
            flightRoot = new GameObject("Meadow flight");
            foreach (var npc in folk)
                if (npc.L == meadow && npc.ch?.go && npc.ch.go.activeInHierarchy)
                {
                    offCamera.Add(npc.ch.go);
                    npc.ch.go.SetActive(false);
                }

            foreach (var f in foes)
            {
                if (f.L != meadow || f.kind != "zombie" || f.gone || f.Dead || !f.ch.go || !f.ch.go.activeInHierarchy)
                    continue;
                // Keep the campaign roster and quest IDs intact. Only human undead cross this shot.
                if (f.campaignModel != "zombie-knight")
                {
                    offCamera.Add(f.ch.go);
                    f.ch.go.SetActive(false);
                    continue;
                }

                var tr = f.ch.go.transform;
                walkers.Add((f, tr.position, tr.rotation, f.act.heading));
            }
        }

        void WalkMeadow(float dt)
        {
            Fly(skyS.tod);
            AdvanceWind(dt);
            sfx?.Bed("amb_wind", .25f);
            if (skyS.tod != 3)
                sfx?.Bed("amb_birds", .21f);
            int slot = 0;
            foreach (var entry in walkers)
            {
                var f = entry.actor;
                if (!f.ch.go || f.Dead || f.gone)
                    continue;
                bool lead = f == walker;
                int lane = lead ? 0 : ++slot;
                float speed = lead ? .83f : .57f + .06f * (lane % 4);
                var dir = new Vector2(.16f, lane % 2 == 0 ? 1 : -1).normalized;
                var start = pos + new Vector3(12 + lane * 3.1f, 0, lead ? -4.9f : lane % 2 == 1 ? 3.8f : -4.75f);
                var point = f.L.OnGround(start.x + dir.x * speed * meadowTime, start.z + dir.y * speed * meadowTime);
                f.act.heading = Mathf.Atan2(dir.x, dir.y);
                f.act.Locomotion(dt, dir, speed, null, new Vector2(point.x, point.z), null, true);
                f.ch.go.transform.SetPositionAndRotation(point, Quaternion.LookRotation(new Vector3(dir.x, 0, dir.y)));
                f.act.Animate(tNow, dt);
                f.bones?.Follow();
            }
        }

        void UpdateSky()
        {
            if (hare)
            {
                hare.gameObject.SetActive(true);
                hare.SetPositionAndRotation(hareSeat, Quaternion.Euler(0, -29, 0));
                if (hareJoints.Length >= 14)
                {
                    hareJoints[0].localRotation = Quaternion.Euler(-24, 0, 0);
                    hareJoints[1].localRotation = Quaternion.Euler(-5, 0, 0);
                    hareJoints[2].localRotation = Quaternion.Euler(12, 0, 0);
                    for (int i = 0; i < 4; i++)
                    {
                        hareJoints[3 + 2 * i].localRotation = Quaternion.Euler(i < 2 ? 22 : -60, 0, 0);
                        hareJoints[4 + 2 * i].localRotation = Quaternion.Euler(i < 2 ? 9 : 104, 0, 0);
                    }

                    hareJoints[12].localRotation = Quaternion.Euler(5, 0, 7);
                    hareJoints[13].localRotation = Quaternion.Euler(-4, 0, -6);
                }
            }

            UpdateGrassActors();
            var mat = ascii.portalSky;
            if (!mat)
                return;
            mat.SetFloat("_TimeShot", meadowTime);
            mat.SetFloat("_Hour", skyS.tod);
            float lens = 39 - 5 * Mathf.SmoothStep(0, 1, meadowTime / MeadowDuration);
            mat.SetFloat("_Zoom", Mathf.Tan(39 * Mathf.Deg2Rad * .5f) / Mathf.Tan(lens * Mathf.Deg2Rad * .5f));
        }

        void CloseMeadow()
        {
            foreach (var pair in silhouettes)
                if (pair.renderer)
                    pair.renderer.shadowCastingMode = pair.mode;
            silhouettes.Clear();
            foreach (var obj in offCamera)
                if (obj)
                    obj.SetActive(true);
            offCamera.Clear();
            if (hare)
            {
                hare.SetPositionAndRotation(hareStart, hareHeading);
                hare.gameObject.SetActive(hareActive);
            }

            if (hare)
                for (int j = 0; j < hareJoints.Length; j++)
                    if (hareJoints[j])
                        hareJoints[j].localRotation = restPose[j];
            hareJoints = null;
            restPose = null;
            hare = null;
            foreach (var item in walkers)
            {
                if (item.actor.ch.go)
                    item.actor.ch.go.transform.SetPositionAndRotation(item.position, item.rotation);
                item.actor.act.heading = item.heading;
            }

            walkers.Clear();
            UpdateGrassActors();
            if (ascii.portalSky)
                Destroy(ascii.portalSky);
            ascii.portalSky = null;
            if (flightRoot)
            {
                var meshes = new HashSet<Mesh>();
                foreach (var mf in flightRoot.GetComponentsInChildren<MeshFilter>(true))
                    if (mf.sharedMesh)
                        meshes.Add(mf.sharedMesh);
                foreach (var m in meshes)
                    Destroy(m);
                Destroy(flightRoot);
            }

            if (flightMaterial)
                Destroy(flightMaterial);
            flock = null;
        }
    }

    public partial class StoryLocation
    {
        internal Transform PortalHare()
        {
            foreach (var animal in campaignAnimals)
                if (animal.model == "hare")
                    return animal.rig.root;
            return null;
        }
    }
}
