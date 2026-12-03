using System.Collections.Generic;
using UnityEngine;

namespace AsciiHero
{
    public partial class StoryLocation
    {
        bool CampaignReserved(Vector2 point)
        {
            foreach (var prop in map.layoutProps)
            {
                if (prop.kind == "forest" || prop.kind == "pen") continue;
                if (prop.rect.Contains(point)) return true;
            }
            return false;
        }

        Vector2? campaignWard;
        internal bool InsideCampaignWard(Vector3 world, out Vector2 away)
        {
            away = Vector2.zero;
            if (!campaignWard.HasValue) return false;
            var center = ToWorld(campaignWard.Value);
            away = new Vector2(world.x - center.x, world.z - center.z);
            return away.sqrMagnitude < 100f;
        }

        System.Collections.IEnumerator BuildCampaignDecor(Mats mats)
        {
            foreach (var wall in map.walls)
            {
                if (!map.interior) break;
                var delta = wall.b - wall.a;
                if (delta.sqrMagnitude < .01f) continue;
                var at = L3((wall.a + wall.b) / 2, 1.15f);
                var rotation = Quaternion.LookRotation(L3(delta));
                MeshGen.Obj(MeshGen.Box(.18f, 2.3f, delta.magnitude + .04f),
                    NatureLib.SeeThrough(mats["WOOD"]), root.transform, at, rotation, true, "Partition");
            }

            foreach (var prop in map.layoutProps)
            {
                var rect = prop.rect;
                switch (prop.kind)
                {
                    case "puddle":
                        var pool = new Pool { c = rect.center, rx = rect.width / 2, ry = rect.height / 2,
                            depth = .06f };
                        pools.Add(pool);
                        WaterMesh(root.transform, mats, pool);
                        drips.Add(new Vector3(pool.c.x, pool.c.y, Rr(0, 1)));
                        break;
                    case "pond":
                        var pond = new Pool { c = rect.center, rx = rect.width / 2, ry = rect.height / 2,
                            depth = .32f };
                        pools.Add(pond);
                        WaterMesh(root.transform, mats, pond);
                        for (int i = 0; i < 13; i++)
                        {
                            float angle = i * 2.4f;
                            var reed = pond.c + new Vector2(Mathf.Cos(angle) * pond.rx, Mathf.Sin(angle) * pond.ry) * .99f;
                            NatureLib.Place("reed", mats, root.transform, MeadowPoint(reed), Rr(0, 360), Rr(.65f, 1.15f));
                        }
                        break;
                    case "river":
                        CampaignBox(mats, root.transform, "Water", "WATER", L3(rect.center,-.12f),
                            new Vector3(rect.width, .05f, rect.height));
                        break;
                    case "dog": case "goose": case "chicken": case "doghouse":
                        string animalAsset = prop.kind == "goose" ? "duck" : prop.kind == "chicken" ? "hen" :
                            prop.kind == "doghouse" ? "kennel" : "dog";
                        var animal = AnimalModel.Place(animalAsset, mats,
                            root.transform, MeadowPoint(rect.center));
                        if (animal != null) animal.root.localRotation = Quaternion.Euler(0,Rr(0,360),0);
                        break;
                    case "bridge":
                        CampaignBox(mats, root.transform, "Bridge", "WOOD", L3(rect.center,-.07f),
                            new Vector3(rect.width, .14f, rect.height));
                        for (float x = rect.xMin + .2f; x < rect.xMax; x += .35f)
                            CampaignBox(mats, root.transform, "Bridge plank", "FLOOR", L3(new Vector2(x, rect.center.y),-.015f),
                                new Vector3(.33f, .07f, rect.height));
                        foreach (float z in new[] { rect.yMin + .12f, rect.yMax - .12f })
                        {
                            CampaignBox(mats, root.transform, "Bridge railing", "BEAM", L3(new Vector2(rect.center.x,z),.7f),
                                new Vector3(rect.width,.12f,.1f));
                            for (float x = rect.xMin + .25f; x < rect.xMax; x += 2)
                                CampaignBox(mats, root.transform, "Bridge post", "WOOD", L3(new Vector2(x,z),.41f),
                                    new Vector3(.14f,.82f,.14f));
                        }
                        break;
                    case "pen":
                        FenceCampaignPen(mats, rect);
                        break;
                    case "garden":
                        for (float z = rect.yMin + .45f; z < rect.yMax; z += 1.05f)
                        for (float x = rect.xMin + .5f; x < rect.xMax; x += 1.25f)
                        {
                            var at = new Vector2(x, z);
                            if (Walk(at)) NatureLib.Place(((int)(z - rect.yMin) % 2 == 0) ? "carrot" : "lettuce",
                                mats, root.transform, MeadowPoint(at), Rr(0, 360), .6f, null, false);
                        }
                        break;
                    case "forest":
                        for (float z = rect.yMin + 1.4f; z < rect.yMax; z += 2.65f)
                        for (float x = rect.xMin + 1.2f; x < rect.xMax; x += 2.65f)
                        {
                            var at = new Vector2(x + Rr(-.6f,.6f), z + Rr(-.6f,.6f));
                            if (BiomeAt(at) != "meadow" || !Walk(at) || CampaignReserved(at)) continue;
                            bool nearPassage = false;
                            foreach (var passage in passages)
                                if ((at - passage.P(region)).sqrMagnitude < 12f) { nearPassage = true; break; }
                            if (nearPassage) continue;
                            PlaceCampaignModel(mats, rnd.Next(3) == 0 ? "birch3" : "pine2",
                                new Rect(at.x - .45f,at.y - .45f,.9f,.9f), Rr(0,360));
                        }
                        break;
                    case "hut":
                    {
                        var hutCenter = MeadowPoint(rect.center);
                        float radius = rect.width * .5f;
                        MeshGen.Obj(MeshGen.Cylinder(radius, radius, 2.45f, 18),
                            NatureLib.SeeThrough(mats["WOOD"]), root.transform, hutCenter + Vector3.up * 1.225f, Quaternion.identity, true, "Hut wall");
                        MeshGen.Obj(MeshGen.Cylinder(radius * 1.13f, .18f, 2.1f, 18),
                            NatureLib.SeeThrough(mats["ROOF"]), root.transform, hutCenter + Vector3.up * 3.5f, Quaternion.identity, true, "Hut roof");
                        colliders.Add(Collider2.Circle(hutCenter.x,hutCenter.z,radius));
                        occluders.Add(new Vector4(hutCenter.x,hutCenter.z,radius,4.5f));
                        var face = Quaternion.Euler(0,prop.yaw,0);
                        MeshGen.Obj(MeshGen.Box(1.13f,1.98f,.12f), mats["BEAM"], root.transform,
                            hutCenter + face * new Vector3(0,.99f,radius), face, true, "Hut door");
                        break;
                    }
                    case "glow_tree":
                        PlaceCampaignModel(mats,"willow",rect,prop.yaw);
                        var lamp = new GameObject("Dryad light").transform;
                        lamp.SetParent(root.transform,false);
                        lamp.localPosition = MeadowPoint(rect.center,1.8f);
                        var glow = lamp.gameObject.AddComponent<Light>();
                        glow.type = LightType.Point;
                        glow.color = new Color(.44f,.98f,.54f);
                        glow.range = 5f;
                        glow.intensity = 1.3f;
                        GlyphLayer.MakeMotes(lamp,Vector3.zero,Quaternion.identity,Vector3.one,
                            new List<Vector3> { Vector3.zero, new Vector3(.65f,.4f,.3f), new Vector3(-.6f,.2f,-.2f) },
                            new List<Vector2> { Vector2.zero, Vector2.one * .35f, Vector2.one * .72f },1,
                            new Color(.55f,1f,.56f),new Vector4(.075f,0,0,.32f));
                        break;
                    case "table": case "bar": case "bed": case "shelf": case "bench_seat":
                    case "totem": case "ward_totem": case "waystone": case "boat": case "burrow": case "shore_lantern":
                    case "pool_table": case "screen": case "projector":
                    case "stove": case "anvil": case "hearth": case "hatch": case "rug":
                    case "stairs": case "altar": case "spear_rack": case "grate":
                        PlaceCampaignFurniture(mats, prop);
                        break;
                    default:
                        PlaceCampaignModel(mats, prop.kind, rect, prop.yaw);
                        break;
                }
                yield return null;
            }

            if (!outdoor) yield break;
            var ground = new List<Vector3>(1024);
            var seeds = new List<float>(1024);
            for (float z = gy0; z < gy0 + gh * CELL; z += 10)
            for (float x = gx0; x < gx0 + gw * CELL; x += 10)
            {
                ground.Clear();
                seeds.Clear();
                int grassCount = bounds.width > 220 ? 340 : 800;
                for (int i = 0; i < grassCount; i++)
                {
                    var p = new Vector2(x + Rr(0, 10), z + Rr(0, 10));
                    string biome = BiomeAt(p);
                    if ((biome != "meadow" && (biome != "forest" || i % 3 != 0)) ||
                        !Walk(p) || CampaignReserved(p) || InTavernYard(L3(p)) || WaterK(p) < 1.12f) continue;
                    ground.Add(MeadowPoint(p));
                    seeds.Add(Rr(0, 1));
                }
                if (ground.Count > 0)
                    GlyphLayer.MakeGrass(ground, seeds, root.transform,
                        Mats.Hex(0x287f3d), Mats.Hex(0x80c75b), 1.35f);

                int canopyCount = bounds.width > 220 ? 7 : 12;
                for (int i = 0; i < canopyCount; i++)
                {
                    var p = new Vector2(x + Rr(.7f, 9.3f), z + Rr(.7f, 9.3f));
                    if (BiomeAt(p) != "forest" || CampaignReserved(p) || PassageNearby(p) || !Walk(p)) continue;
                    string tree = i % 4 == 0 ? "birch3" : i % 4 == 1 ? "oak3" : "pine2";
                    float width = Rr(2.6f,4.7f);
                    PlaceCampaignModel(mats,tree,new Rect(p.x-width/2,p.y-width/2,width,width),Rr(0,360));
                }

                for (int i = 0; i < 4; i++)
                {
                    var p = new Vector2(x + Rr(0, 10), z + Rr(0, 10));
                    if ((BiomeAt(p) != "meadow" && BiomeAt(p) != "forest") || CampaignReserved(p) || InTavernYard(L3(p)) ||
                        WaterK(p) < 1.2f) continue;
                    string kind = i == 0 ? "bush1" : i == 1 ? "flower3" : i == 2 ? "fern3" : "rock3";
                    NatureLib.Place(kind, mats, root.transform, MeadowPoint(p), Rr(0, 360), Rr(.48f, .9f), null, false);
                }
                yield return null;
            }
            BuildMeadowInsects(mats);
        }

        bool PassageNearby(Vector2 point)
        {
            foreach (var passage in passages)
                if ((point - passage.P(region)).sqrMagnitude < 12f) return true;
            return false;
        }

        void FenceCampaignPen(Mats mats, Rect rect)
        {
            void Side(Vector2 a, Vector2 b)
            {
                var d = b - a;
                int count = Mathf.Max(1, Mathf.RoundToInt(d.magnitude / 1.9f));
                for (int i = 0; i < count; i++)
                {
                    var at = Vector2.Lerp(a,b,(i + .5f) / count);
                    NatureLib.Place("fence", mats, root.transform, MeadowPoint(at),
                        Mathf.Atan2(d.y,d.x) * Mathf.Rad2Deg, d.magnitude / (count * 1.9f));
                }
                AddCampaignCollider(Rect.MinMaxRect(Mathf.Min(a.x,b.x)-.13f, Mathf.Min(a.y,b.y)-.13f,
                    Mathf.Max(a.x,b.x)+.13f, Mathf.Max(a.y,b.y)+.13f));
            }

            var nw = rect.min;
            var ne = new Vector2(rect.xMax,rect.yMin);
            var sw = new Vector2(rect.xMin,rect.yMax);
            var se = rect.max;
            Side(nw,new Vector2(rect.center.x - .8f,rect.yMin));
            Side(new Vector2(rect.center.x + .8f,rect.yMin),ne);
            Side(sw,se);
            Side(nw,sw);
            Side(ne,se);
        }

        void PlaceCampaignModel(Mats mats, string kind, Rect rect, float yaw)
        {
            bool building = kind.StartsWith("house") || kind == "stable" || kind == "watchtower" ||
                kind == "smithy" || kind == "inn";
            var size = NatureLib.Size(kind);
            float scale = Mathf.Min(rect.width / Mathf.Max(.1f,size.x), rect.height / Mathf.Max(.1f,size.z));
            var holder = NatureLib.Place(kind, mats, root.transform, MeadowPoint(rect.center), yaw,
                Mathf.Max(.15f,scale), building ? (System.Func<string,Material>)(key => NatureLib.SeeThrough(mats[key])) : null);
            if (building)
            {
                var dimensions = Mathf.Abs(yaw) % 180 > 45
                    ? new Vector2(rect.height, rect.width) : rect.size;
                holder.transform.localScale = new Vector3(dimensions.x / Mathf.Max(.1f, size.x * scale),1,
                    dimensions.y / Mathf.Max(.1f, size.z * scale));
                AddCampaignCollider(rect);
                var at = holder.transform.localPosition;
                occluders.Add(new Vector4(at.x,at.z,Mathf.Max(rect.width,rect.height)*.48f,size.y*scale));
            }
            else if (kind == "well" || kind == "hay" || kind.StartsWith("rock") || kind.StartsWith("mrock") ||
                kind.StartsWith("oak") || kind.StartsWith("pine") || kind.StartsWith("birch"))
            {
                var p = L3(rect.center);
                float factor = kind.StartsWith("oak") || kind.StartsWith("pine") || kind.StartsWith("birch") ? .21f : .45f;
                colliders.Add(Collider2.Circle(p.x,p.z,Mathf.Min(rect.width, rect.height)*factor));
            }
        }

        void AddCampaignCollider(Rect r)
        {
            colliders.Add(Collider2.Box(-r.xMax,-r.xMin,r.yMin,r.yMax));
        }

        static void CampaignBox(Mats mats, Transform parent, string name, string material, Vector3 position, Vector3 size)
        {
            MeshGen.Obj(MeshGen.Box(size.x,size.y,size.z), mats[material], parent, position,
                Quaternion.identity, true, name);
        }

        void PlaceCampaignFurniture(Mats mats, StoryMap.LayoutProp prop)
        {
            var r = prop.rect;
            var at = MeadowPoint(r.center);
            var holder = new GameObject(prop.kind).transform;
            holder.SetParent(root.transform, false);
            holder.localPosition = at;
            holder.localRotation = Quaternion.Euler(0,prop.yaw,0);
            float w = r.width, d = r.height;
            void Box(string mat, float x, float y, float z, float sx, float sy, float sz) =>
                CampaignBox(mats,holder,prop.kind,mat,new Vector3(x,y,z),new Vector3(sx,sy,sz));
            void Surface(string mat, float y, float thickness) => Box(mat,0,y,0,w,thickness,d);
            bool blocks = true;
            switch (prop.kind)
            {
                case "table": case "bench_seat": case "pool_table":
                    float height = prop.kind == "bench_seat" ? .42f : .75f;
                    Surface("WOOD", height, .1f);
                    for (int x = -1; x <= 1; x += 2)
                    for (int z = -1; z <= 1; z += 2)
                        Box("BEAM", x * w * .38f, height * .47f, z * d * .38f, .1f,height *.94f,.1f);
                    if (prop.kind == "pool_table")
                    {
                        Box("MOSS",0,height+.055f,0,w*.87f,.035f,d*.86f);
                        foreach (float side in new[] {-1f, 1f})
                        {
                            Box("BEAM",side*w*.47f,height+.075f,0,w*.06f,.06f,d);
                            Box("BEAM",0,height+.075f,side*d*.47f,w,.06f,d*.06f);
                        }
                    }
                    break;
                case "screen":
                    Box("BEAM",0,1.3f,0,w,1.44f,Mathf.Max(.08f,d));
                    Box("LINEN",0,1.31f,-d*.5f,w*.9f,1.24f,.024f);
                    blocks = false;
                    break;
                case "projector":
                    Surface("WOOD",.37f,.74f);
                    Box("DARK",0,.89f,0,w*.65f,.27f,d*.61f);
                    break;
                case "bed":
                    Surface("WOOD",.28f,.22f);
                    Surface("LINEN",.43f,.16f);
                    if (w >= d) Box("LINEN",w*.32f,.54f,0,w*.24f,.13f,d*.77f);
                    else Box("LINEN",0,.54f,-d*.32f,w*.77f,.13f,d*.24f);
                    break;
                case "shelf":
                    Surface("WOOD",.34f,.09f); Surface("WOOD",.81f,.09f); Surface("WOOD",1.3f,.09f);
                    Box("BEAM",w/2, .7f,0,.08f,1.4f,d); Box("BEAM",-w/2,.7f,0,.08f,1.4f,d);
                    for (int i = 0; i < 4; i++)
                        Box("DARK",(i-1.5f)*w/5,.96f,0,.11f,.21f,Mathf.Min(.18f,d*.6f));
                    break;
                case "bar":
                    Surface("WOOD",.49f,.95f); Surface("BEAM",.98f,.12f);
                    break;
                case "stove": case "hearth":
                    Surface("ROCK",.25f,.5f); Surface("WETROCK",.57f,.14f);
                    CampaignLamp(holder,new Vector3(0,.62f,0),true);
                    break;
                case "ward_totem":
                    campaignWard = r.center;
                    goto case "totem";
                case "totem":
                    Box("ROCK",0,.18f,0,w,.36f,d);
                    Box("BEAM",0,1.78f,0,w*.5f,2.85f,d*.5f);
                    Box("RED",0,2.34f,0,w*.66f,.28f,d*.6f);
                    Box("LINEN",0,2.81f,0,w*.72f,.24f,d*.69f);
                    NatureLib.Place("skull", mats, holder, new Vector3(0,3.2f,0),0,1.7f);
                    break;
                case "shore_lantern":
                    Box("ROCK",0,.1f,0,w,.2f,d);
                    Box("BEAM",0,1.15f,0,.14f,2.1f,.14f);
                    Box("STEEL",0,2.22f,0,.39f,.08f,.39f);
                    CampaignLamp(holder,new Vector3(0,2.1f,0),true);
                    blocks = false;
                    break;
                case "waystone":
                    MeshGen.Obj(Cave.CaveMesh("stone",new Vector3(w,.5f,d),false),mats["WETROCK"],
                        holder,new Vector3(0,.16f,0),Quaternion.Euler(0,26,0),true,"Waystone");
                    blocks = false;
                    break;
                case "boat":
                    Surface("WOOD",.17f,.25f);
                    Box("BEAM",0,.36f,d*.42f,w,.38f,.12f);
                    Box("BEAM",0,.36f,-d*.42f,w,.38f,.12f);
                    Box("WOOD",0,.4f,0,.17f,.08f,d);
                    blocks = false;
                    break;
                case "burrow":
                    Surface("DARK",.018f,.026f);
                    blocks = false;
                    break;
                case "altar":
                    Surface("ROCK",.35f,.7f); Surface("WETROCK",.77f,.15f);
                    CampaignLamp(holder,new Vector3(w*.39f,.9f,0),true);
                    break;
                case "anvil":
                    Box("WOOD",0,.25f,0,w*.6f,.5f,d*.63f); Surface("STEEL",.59f,.16f);
                    break;
                case "spear_rack": case "grate":
                    for (int i = 0; i < 6; i++)
                        Box("STEEL",(i-2.5f)*w*.16f,.74f,0,.058f,1.42f,Mathf.Min(.10f,d));
                    Surface("BEAM",.14f,.22f);
                    break;
                case "stairs":
                    for (int i = 0; i < 6; i++)
                        Box("WOOD",0,(i+1)*.025f,(i-2.5f)*d/6,w,(i+1)*.05f,d/6);
                    blocks = false;
                    break;
                case "rug":
                    Surface("LINEN",.021f,.02f);
                    blocks = false;
                    break;
                default:
                    Surface("BEAM",.04f,.08f);
                    blocks = false;
                    break;
            }
            if (blocks) AddCampaignCollider(r);
            if (map.interior && prop.kind == "bar") CampaignLamp(holder,new Vector3(0,1.3f,0),false);
        }

        static void CampaignLamp(Transform parent, Vector3 at, bool fire)
        {
            var node = new GameObject("Lamp").transform;
            node.SetParent(parent,false);
            node.localPosition = at;
            var light = node.gameObject.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(1f,.65f,.38f);
            light.range = 4;
            light.intensity = .75f;
            light.shadows = LightShadows.None;
            if (fire)
                GlyphLayer.MakeFire(node,Vector3.zero,.034f,.036f,.16f,.04f,12,.58f);
        }

        internal void PlaceCampaignCorpse(Mats mats, Vector2 at, bool rat)
        {
            var body = MeshGen.Obj(Cave.CaveMesh(rat ? "anat_curl" : "anat_lie",
                    Vector3.one * (rat ? .82f : 1f)), mats[rat ? "BONE" : "STEEL"],
                root.transform, MeadowPoint(at), Quaternion.Euler(0,Rr(0,360),0), false, "Battlefield remains");
            GlyphLayer.Build(body);
        }
    }
}
