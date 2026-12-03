using System.Collections.Generic;
using UnityEngine;

namespace AsciiHero
{
    public partial class StoryLocation
    {
        sealed class Butterfly
        {
            public Transform root, left, right;
            public Vector2 center;
            public float phase, radius, height, speed;
        }

        readonly List<Butterfly> butterflies = new List<Butterfly>();
        GameObject meadowButterflies, meadowFireflies;

        internal bool HasMeadowInsects => meadowButterflies != null;

        void BuildMeadowInsects(Mats mats)
        {
            // Cull the parent as scenery. Time of day controls the two children independently.
            var meadowInsects = new GameObject("Meadow insects").transform;
            meadowInsects.SetParent(root.transform, false);
            meadowButterflies = new GameObject("Meadow butterflies");
            meadowButterflies.transform.SetParent(meadowInsects, false);
            BuildButterflies(mats, meadowButterflies.transform);

            var points = new List<Vector3>();
            var seeds = new List<Vector2>();
            var random = new System.Random(76481);
            float Rand() => (float)random.NextDouble();
            for (int i = 0; i < 650 && points.Count < 100; i++)
            {
                var m = new Vector2(Mathf.Lerp(gx0,gx0+gw*CELL,Rand()),
                    Mathf.Lerp(gy0,gy0+gh*CELL,Rand()));
                if (!Walk(m) || BiomeAt(m) != "meadow" && BiomeAt(m) != "forest" || WallDist(m) < .8f ||
                    ClearedMeadow(m) || InTavernYard(L3(m)) || CampaignShore(m) > -.5f) continue;
                points.Add(MeadowPoint(m,Mathf.Lerp(.45f,1.55f,Rand())));
                seeds.Add(new Vector2(0,Rand()));
            }
            if (points.Count > 0)
            {
                meadowFireflies = GlyphLayer.MakeMotes(meadowInsects,Vector3.zero,Quaternion.identity,
                    Vector3.one,points,seeds,1,new Color(.85f,1f,.45f)*1.3f,new Vector4(.055f,0,0,.5f));
                if (meadowFireflies != null) meadowFireflies.SetActive(false);
            }
        }

        internal void SetMeadowNight(bool night)
        {
            if (meadowButterflies == null) return;
            if (meadowButterflies.activeSelf == night) meadowButterflies.SetActive(!night);
            if (meadowFireflies != null && meadowFireflies.activeSelf != night)
                meadowFireflies.SetActive(night);
        }

        void BuildButterflies(Mats mats, Transform holder)
        {
            var random = new System.Random(76342);
            float Rand(float a,float b) => Mathf.Lerp(a,b,(float)random.NextDouble());

            var wing = new Mesh { name = "Butterfly wing" };
            wing.vertices = new[] {
                Vector3.zero,new Vector3(.098f,0,.094f),new Vector3(.175f,0,.044f),
                new Vector3(.139f,0,-.031f),new Vector3(.097f,0,-.085f),new Vector3(.025f,0,-.068f)
            };
            wing.triangles = new[] { 0,2,1,0,3,2,0,4,3,0,5,4,0,1,2,0,2,3,0,3,4,0,4,5 };
            wing.RecalculateNormals();
            wing.normals = new[] { Vector3.up,Vector3.up,Vector3.up,Vector3.up,Vector3.up,Vector3.up };
            MeshGen.AddGlyphUV(wing,false);
            var body = MeshGen.Box(.026f,.026f,.145f);
            MeshGen.AddGlyphUV(body,false);
            uint[] colors = { 0xf1a350,0xb19aef,0xf6e6aa,0x76c9ec };
            var wings = new Material[colors.Length];
            for (int i = 0; i < colors.Length; i++) wings[i] = mats.Tint("LINEN",colors[i]);
            var dark = mats.Tint("LINEN",0x372b30);

            float habitat = AreaOf("meadow") + AreaOf("forest") * .35f;
            int count = Mathf.Clamp(Mathf.RoundToInt(habitat/95f),10,34);
            for (int i = 0; i < count; i++)
            {
                Vector2 center = Vector2.zero;
                bool found = false;
                for (int attempt = 0; attempt < 100; attempt++)
                {
                    center = flowerPatches.Count > 0 && attempt < 18
                        ? flowerPatches[random.Next(flowerPatches.Count)] + new Vector2(Rand(-1f,1f),Rand(-1f,1f))
                        : new Vector2(Rand(gx0,gx0+gw*CELL),Rand(gy0,gy0+gh*CELL));
                    string biome = BiomeAt(center);
                    if (!Walk(center) || biome != "meadow" && biome != "forest" || !Free(center,.55f) ||
                        RoadD(center) < 2f || ClearedMeadow(center) || WallDist(center) < 1.1f || InTavernYard(L3(center))
                        || CampaignReserved(center)) continue;
                    found = true;
                    break;
                }
                if (!found) continue;

                var parent = new GameObject("Butterfly").transform;
                parent.SetParent(holder,false);
                parent.localPosition = MeadowPoint(center,1);
                var mat = wings[i%wings.Length];
                var right = MeshGen.Obj(wing,mat,parent,Vector3.zero,Quaternion.identity,false,"Right wing").transform;
                var left = MeshGen.Obj(wing,mat,parent,Vector3.zero,Quaternion.identity,false,"Left wing").transform;
                left.localScale = new Vector3(-1,1,1);
                MeshGen.Obj(body,dark,parent,Vector3.zero,Quaternion.identity,false,"Body");
                butterflies.Add(new Butterfly {
                    root=parent,left=left,right=right,center=center,phase=Rand(0,6.28f),
                    radius=Rand(.45f,1.25f),height=Rand(.62f,1.35f),speed=Rand(.75f,1.35f)
                });
            }
        }

        void UpdateButterflies(float t)
        {
            if (meadowButterflies == null || !meadowButterflies.activeInHierarchy) return;
            foreach (var b in butterflies)
            {
                var center = L3(b.center);
                bool near = (new Vector2(center.x-focus.x,center.z-focus.z)).sqrMagnitude < 20*20;
                if (b.root.gameObject.activeSelf != near) b.root.gameObject.SetActive(near);
                if (!near) continue;

                float phase = t*b.speed+b.phase;
                var offset = new Vector2(Mathf.Sin(phase),Mathf.Sin(phase*1.56f)) * b.radius;
                float height = b.height+.23f*Mathf.Sin(phase*2.23f)+.09f*Mathf.Sin(phase*5.2f);
                b.root.localPosition = MeadowPoint(b.center+offset,height);
                var tangent = new Vector3(-Mathf.Cos(phase),0,1.56f*Mathf.Cos(phase*1.56f));
                if (tangent.sqrMagnitude > .001f) b.root.localRotation = Quaternion.LookRotation(tangent);
                float flap = 25f+53f*Mathf.Sin(t*57f*b.speed+b.phase);
                b.right.localRotation = Quaternion.Euler(0,0,flap);
                b.left.localRotation = Quaternion.Euler(0,0,-flap);
            }
        }
    }
}
