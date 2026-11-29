using System.Collections.Generic;
using UnityEngine;

namespace AsciiHero
{
    sealed class MeadowSign
    {
        public Vector3 position;
        public string[] names;
        public Vector3[] destinations;

        public string Label(Camera camera)
        {
            var labels = new string[names.Length];
            for (int i = 0; i < names.Length; i++)
            {
                var d = camera.transform.InverseTransformDirection(destinations[i]-position);
                string arrow = Mathf.Abs(d.x) > Mathf.Abs(d.y)
                    ? (d.x < 0 ? "←" : "→") : (d.y < 0 ? "↓" : "↑");
                labels[i] = arrow+" "+names[i];
            }
            return string.Join("    ",labels);
        }
    }

    public partial class StoryLocation
    {
        readonly List<MeadowSign> meadowSigns = new List<MeadowSign>();
        readonly List<Rect> meadowClearings = new List<Rect>();
        readonly Dictionary<string,Vector2> meadowZombieHomes = new Dictionary<string,Vector2>();

        internal MeadowSign ClosestMeadowSign(Vector3 world)
        {
            MeadowSign best = null;
            float distance = 2.3f*2.3f;
            foreach (var sign in meadowSigns)
            {
                float candidate = (world-(sign.position+origin)).sqrMagnitude;
                if (candidate >= distance) continue;
                best = sign;
                distance = candidate;
            }
            return best;
        }

        internal Vector3 MeadowZombieHome(string id, Vector3 original)
        {
            return meadowZombieHomes.TryGetValue(id,out var m) ? ToWorld(m) : original;
        }

        bool ClearedMeadow(Vector2 m)
        {
            foreach (var clearing in meadowClearings)
                if (clearing.Contains(m)) return true;
            return false;
        }

        void BuildMeadowLandmarks(Mats mats, Vector2 innDoor)
        {
            var random = new System.Random(74110);
            float Rand(float a, float b) => Mathf.Lerp(a,b,(float)random.NextDouble());
            Transform Scene(string title, Vector2 at)
            {
                var group = new GameObject(title).transform;
                group.SetParent(root.transform,false);
                group.localPosition = MeadowPoint(at);
                return group;
            }
            void Prop(Transform parent, string name, Vector2 offset, float size = 1,
                float yaw = 0, float radius = 0, float height = 0)
            {
                var local = parent.localPosition+L3(offset,height);
                var m = new Vector2(-local.x,local.z);
                if (!Walk(m)) return;
                var item = NatureLib.Place(name,mats,parent,MeadowPoint(m,height)-parent.localPosition,yaw,size);
                if (name == "cart" || name == "bench" || name == "fence" || name == "wall")
                    item.transform.localRotation = Quaternion.FromToRotation(Vector3.up,MeadowNormal(m))*item.transform.localRotation;
                if (radius > 0) colliders.Add(Collider2.Circle(local.x,local.z,radius));
                if (name.StartsWith("oak")) occluders.Add(new Vector4(local.x,local.z,1.7f,4.5f));
            }
            void MeshyProp(Transform parent, string name, Vector2 offset, float yaw = 0)
            {
                var local = parent.localPosition+L3(offset);
                var item = AnimalModel.Place(name,mats,parent,MeadowPoint(new Vector2(-local.x,local.z))-parent.localPosition);
                if (item != null) item.root.localRotation = Quaternion.Euler(0,yaw,0);
            }
            void Clear(Vector2 at, float x, float z)
                => meadowClearings.Add(Rect.MinMaxRect(at.x-x,at.y-z,at.x+x,at.y+z));
            void Lantern(Transform parent, Vector2 offset, float height)
            {
                var node = new GameObject("Lantern").transform;
                node.SetParent(parent,false);
                var local = parent.localPosition+L3(offset);
                node.localPosition = MeadowPoint(new Vector2(-local.x,local.z),height)-parent.localPosition;
                GlyphLayer.MakeFire(node,Vector3.zero,.034f,.036f,.16f,.04f,12,.58f);
                var bulb = node.gameObject.AddComponent<Light>();
                bulb.type = LightType.Point; bulb.color = new Color(1f,.61f,.31f);
                bulb.intensity = .85f; bulb.range = 3.9f; bulb.shadows = LightShadows.None;
            }
            Vector2 Site(Vector2 proposed, float roadClearance, float half = 0)
            {
                for (int ring = 0; ring <= 5; ring++)
                    for (int n = 0; n < (ring == 0 ? 1 : 16); n++)
                    {
                        float angle = n*Mathf.PI/8;
                        var m = proposed+new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*ring*1.8f;
                        if (!Walk(m) || BiomeAt(m) != "meadow" || InTavernYard(L3(m))) continue;
                        if (RoadD(m) < roadClearance) continue;
                        if (half <= 0 || Walk(m+new Vector2(half,half)) && Walk(m-new Vector2(half,half))
                            && Walk(m+new Vector2(half,-half)) && Walk(m+new Vector2(-half,half))) return m;
                    }
                return proposed;
            }
            Vector2 Verge(Vector2 near)
            {
                Vector2 best = Site(near,1.65f);
                float score = 9999f;
                for (int x = -10; x <= 10; x++)
                    for (int z = -10; z <= 10; z++)
                    {
                        var q = near+new Vector2(x,z)*.65f;
                        if (!Walk(q) || BiomeAt(q) != "meadow" || InTavernYard(L3(q))) continue;
                        float road = RoadD(q);
                        if (road < 1.6f) continue;
                        float k = (q-near).sqrMagnitude+7*Mathf.Abs(road-1.9f);
                        if (k >= score) continue;
                        score = k; best = q;
                    }
                return best;
            }

            var cropAt = Site(new Vector2(-45,48),5.2f,3.3f);
            var crop = Scene("Tavern allotment",cropAt);
            Clear(cropAt,3.45f,3.1f);
            // Low raised rows, a gap in the old fence and a short way out of the plot.
            for (int row = -2; row <= 2; row++)
            {
                var line = new[] { new Vector2(-row*1.02f,-2.6f),new Vector2(-row*1.02f,2.45f) };
                MeadowPath(crop,mats["MUD"],line,.34f,.009f,"Cultivated row",mats["GROUND"]);
                for (int i = 0; i < 7; i++)
                    Prop(crop,row < 0 ? "carrot" : row == 2 ? "pumpkin3" : "lettuce",
                        new Vector2(row*1.02f+Rand(-.10f,.10f),-2.34f+i*.7f),Rand(.65f,1.05f),Rand(0,360));
            }
            for (int i = -1; i <= 1; i++)
            {
                Prop(crop,"fence",new Vector2(i*2.06f,-2.95f),1,0,.69f);
                if (i != 0) Prop(crop,"fence",new Vector2(i*2.06f,2.85f),1,0,.69f);
                Prop(crop,"fence",new Vector2(-3.1f,i*1.96f),1,90,.67f);
            }
            Prop(crop,"log",new Vector2(.62f,3.0f),.52f,37);
            Prop(crop,"market1",new Vector2(3.35f,-2.05f),.64f,0,.67f);
            Prop(crop,"hay",new Vector2(3.2f,-1.72f),.44f,22);
            Prop(crop,"bags",new Vector2(3.05f,-.75f),.54f,35);
            MeshyProp(crop,"scarecrow",new Vector2(-.1f,-.82f),12);

            var cartAt = Verge(new Vector2(-31f,56f));
            var cart = Scene("Abandoned wagon",cartAt);
            Prop(cart,"cart",Vector2.zero,.92f,27,.86f);
            var cartYaw = Quaternion.Euler(0,27,0);
            foreach (float x in new[] { -.56f, .56f })
            {
                var start = cartYaw*new Vector3(x,0,-3.1f);
                var end = cartYaw*new Vector3(x,0,-.3f);
                var track = new[] { new Vector2(start.x,start.z),new Vector2(end.x,end.z) };
                MeadowPath(cart,mats["MUD"],track,.11f,.012f,"Wagon rut",mats["GROUND"]);
            }
            MeshyProp(cart,"wheel",new Vector2(-.63f,.84f),74);
            Prop(cart,"crate",new Vector2(.8f,.65f),.66f,31,.29f);
            Prop(cart,"bags",new Vector2(-.65f,1.40f),.72f,-44);
            for (int i = 0; i < 11; i++)
                Prop(cart,"apple",new Vector2(Rand(-.60f,1.25f),.85f+i*.22f),Rand(.60f,.84f),Rand(0,360));
            for (int i = 0; i < 7; i++)
                Prop(cart,"log",new Vector2(Rand(-1.05f,1.2f),Rand(-.5f,2f)),.18f,Rand(0,360));

            var orchardAt = Site(new Vector2(-52f,73f),4.8f,3.0f);
            var orchard = Scene("Old orchard",orchardAt);
            for (int x = -1; x <= 1; x++)
                for (int z = -1; z <= 1; z++)
                    if (x != 0 || z != 0)
                        Prop(orchard,(x+z)%2==0 ? "oak3" : "oak5",
                            new Vector2(x*2.1f+Rand(-.19f,.19f),z*2.08f+Rand(-.23f,.23f)),
                            Rand(.52f,.68f),Rand(0,360),.27f);
            for (int z = -1; z <= 1; z++)
                Prop(orchard,"wall",new Vector2(-3.1f,z*1.86f),.56f,90,.68f);
            Prop(orchard,"bench",new Vector2(.5f,-2.88f),.83f,5,.34f);
            Prop(orchard,"crate",new Vector2(-.27f,-1.8f),.46f,12);
            for (int i = 0; i < 7; i++) Prop(orchard,"apple",new Vector2(Rand(-1,1),Rand(-2,0)),.76f,Rand(0,360));

            var chapelAt = Site(new Vector2(-32f,85f),3.1f,1.8f);
            var chapel = Scene("Wayside chapel",chapelAt);
            MeshyProp(chapel,"shrine",Vector2.zero,18);
            colliders.Add(Collider2.Circle(-chapelAt.x,chapelAt.y,.80f));
            Prop(chapel,"bench",new Vector2(1.4f,1.2f),.78f,25,.34f);
            Prop(chapel,"vase",new Vector2(-.85f,.96f),.46f,30);
            Prop(chapel,"flowers",new Vector2(-1.13f,-.86f),.62f,5);
            Prop(chapel,"banner",new Vector2(-1.4f,.2f),.65f,24);
            Lantern(chapel,new Vector2(-.53f,.70f),.36f);
            Lantern(chapel,new Vector2(.55f,.58f),.42f);
            Clear(chapelAt,1.45f,1.2f);

            Vector2 caveApproach = new Vector2(-8f,75f);
            foreach (var passage in passages)
                if (passage.Style(region) == "mouth") { caveApproach = passage.P(region)-passage.N(region)*5; break; }
            var loggingAt = Site(caveApproach,2.8f,2);
            var logging = Scene("Woodcutters' shelter",loggingAt);
            Prop(logging,"market2",new Vector2(.8f,-.6f),.76f,-13,.74f);
            Prop(logging,"stump",new Vector2(-.9f,.58f),.69f,30,.35f);
            Prop(logging,"logm",new Vector2(-1.39f,1.47f),.87f,67,.5f);
            Prop(logging,"fern3",new Vector2(-1.24f,1.83f),.85f,50);
            Prop(logging,"mush3",new Vector2(-1.24f,.89f),.86f,34);
            for (int j = 0; j < 5; j++)
                Prop(logging,"log",new Vector2(.41f+j%3*.21f,.36f),.53f,87,0,j/3*.18f);

            var rocks = new[] {
                Site(new Vector2(-47f,63f),2.4f), Site(new Vector2(-22f,54f),2.4f),
                Site(new Vector2(-42f,88f),2.4f), Site(new Vector2(-14f,91f),2.4f)
            };
            for (int i = 0; i < rocks.Length; i++)
            {
                var cluster = Scene("Glacial boulder",rocks[i]);
                Prop(cluster,new[] { "mrock3","rock7","mrock6","rock3" }[i],Vector2.zero,1.14f+i*.21f,35+i*99,.66f+i*.08f);
                Prop(cluster,"fern3",new Vector2(.75f,.41f),.85f,43);
                if (i%2 == 0) Prop(cluster,"rock1",new Vector2(-.81f,-.35f),.57f,94,.27f);
            }

            void Sign(Vector2 near, bool lit)
            {
                var at = Verge(near);
                var post = Scene("Meadow signpost",at);
                MeshyProp(post,"sign",Vector2.zero,0);
                colliders.Add(Collider2.Circle(-at.x,at.y,.19f));
                if (lit) Lantern(post,new Vector2(.19f,0),1.32f);
                meadowSigns.Add(new MeadowSign {
                    position=MeadowPoint(at),
                    names=new[] { "Трактир", "Часовня", "Старый сад" },
                    destinations=new[] { L3(innDoor),L3(chapelAt),L3(orchardAt) }
                });
            }
            Sign(innDoor+new Vector2(2.8f,6.8f),true);
            Sign(new Vector2(-31f,65f),false);
            Sign(new Vector2(-41f,77f),false);

            // Link landmarks from the road without flattening their surrounding meadow.
            void BranchTo(Vector2 end)
            {
                Vector2 start = innDoor;
                float distance = float.PositiveInfinity;
                foreach (var path in roads)
                    foreach (var p in path)
                    {
                        float d = (p-end).sqrMagnitude;
                        if (d > distance || d < 2f) continue;
                        start=p; distance=d;
                    }
                var line = PathPoints(start,end);
                if (line.Count < 2) return;
                MeadowPath(root.transform,mats["ROAD"],Local(line),.37f,.010f,"Meadow footpath",mats["GROUND"]);
                roads.Add(line.ToArray()); roadWidths.Add(.37f);
            }
            BranchTo(cropAt+new Vector2(0,3.1f));
            BranchTo(orchardAt+new Vector2(1.95f,2.65f));
            BranchTo(chapelAt+new Vector2(.32f,1.75f));

            void Zombie(string id, Vector2 near)
            {
                var at = Site(near,.5f);
                var local = L3(at);
                var p = new Vector2(local.x,local.z);
                if (Walk(at) && (CollideRaw(p,.27f)-p).sqrMagnitude < 1e-4f) meadowZombieHomes[id] = at;
            }
            Zombie("hf-199",cartAt+new Vector2(1.7f,.73f));
            Zombie("hf-200",cartAt+new Vector2(4.8f,2.5f));
            Zombie("hf-201",chapelAt+new Vector2(1.9f,2.10f));
        }
    }
}
