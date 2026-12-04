using System.Collections.Generic;
using UnityEngine;

namespace AsciiHero
{
    public partial class StoryLocation
    {
        // Map layers are authored as overlapping rectangles. Resolve them once so a
        // road or lake bed never draws coplanar triangles over the grass below it.
        const float CampaignWaterLevel = -.55f;
        const float CampaignSceneryReach = 22f;
        Rect? campaignRiver;
        Rect campaignGroundBounds;
        bool campaignWoodland;
        readonly Dictionary<long,StoryMap.Tile> campaignScenery = new Dictionary<long,StoryMap.Tile>();
        readonly List<Pool> campaignPonds = new List<Pool>();
        readonly Dictionary<long,List<Rect>> levelFootprints = new Dictionary<long,List<Rect>>();
        float[] shore;
        int shoreX, shoreZ, shoreWidth, shoreHeight;
        readonly List<Bounds> campaignWaterBounds = new List<Bounds>();

        string CampaignBaseTile(Dictionary<long,string> layer, Vector2 p)
        {
            layer.TryGetValue(Key(Mathf.FloorToInt(p.x / map.tile), Mathf.FloorToInt(p.y / map.tile)), out var biome);
            return biome;
        }

        void PrepareCampaignTerrain()
        {
            if (myTiles.Count == 0) return;
            var layers = new Dictionary<long,string>();
            var dry = new Dictionary<long,string>();
            int minX = int.MaxValue, minZ = int.MaxValue, maxX = int.MinValue, maxZ = int.MinValue;
            foreach (var t in myTiles)
            {
                long key = Key(t.i,t.j);
                layers[key] = t.b;
                if (t.b != "road" && t.b != "water" && t.b != "bridge") dry[key] = t.b;
                minX = Mathf.Min(minX,t.i); minZ = Mathf.Min(minZ,t.j);
                maxX = Mathf.Max(maxX,t.i); maxZ = Mathf.Max(maxZ,t.j);
            }
            foreach (var prop in map.layoutProps)
            {
                var rect = prop.rect;
                if (prop.kind == "river") campaignRiver = rect;
                if (prop.kind == "pond") campaignPonds.Add(new Pool { c = rect.center, rx = rect.width*.5f, ry = rect.height*.5f });
                if (CampaignBuilding(prop.kind) || prop.kind == "pen") LevelCampaignFootprint(rect);
            }

            campaignGroundBounds = Rect.MinMaxRect(minX * map.tile, minZ * map.tile,
                (maxX + 1) * map.tile, (maxZ + 1) * map.tile);
            int reach = Mathf.CeilToInt(CampaignSceneryReach / map.tile);
            int padding = reach + 2;
            shoreX = minX - padding;
            shoreZ = minZ - padding;
            shoreWidth = maxX - minX + padding * 2 + 1;
            shoreHeight = maxZ - minZ + padding * 2 + 1;
            var wet = new bool[shoreWidth * shoreHeight];
            var unique = new List<StoryMap.Tile>(layers.Count);
            bool anyWater = false;
            for (int j = minZ; j <= maxZ; j++)
            for (int i = minX; i <= maxX; i++)
            {
                long key = Key(i,j);
                var p = new Vector2((i+.5f)*map.tile,(j+.5f)*map.tile);
                bool hasGround = layers.TryGetValue(key,out var biome);
                // The original plan leaves the river corridor empty between the
                // two banks. Fill that gap with bed or land as the river bends.
                if (!hasGround && (!campaignRiver.HasValue || !campaignRiver.Value.Contains(p))) continue;
                float pinned = CampaignAnchorWeight(p);
                var bend = new Vector2(
                    1.65f*Mathf.Sin(p.y*.18f) + .55f*Mathf.Sin(p.y*.41f+p.x*.03f),
                    1.55f*Mathf.Sin(p.x*.17f+.6f) + .47f*Mathf.Sin(p.x*.39f-p.y*.04f));
                var shifted = p + bend * pinned;
                string sample = CampaignBaseTile(layers,shifted) ?? biome;
                bool bridge = biome == "bridge";
                bool isWet = sample == "water";
                if (bridge && !isWet)
                {
                    foreach (var deck in map.bridgeFootprints)
                    {
                        if (!deck.Contains(p)) continue;
                        // Extend the channel beneath the deck from the adjoining
                        // shoreline. The bridge remains a dry walking surface.
                        var delta = deck.width > deck.height ? Vector2.up*(deck.height*.5f+map.tile)
                            : Vector2.right*(deck.width*.5f+map.tile);
                        isWet = CampaignBaseTile(layers,p+delta) == "water" || CampaignBaseTile(layers,p-delta) == "water";
                        break;
                    }
                }
                if (campaignRiver.HasValue)
                {
                    var r = campaignRiver.Value;
                    float center = r.center.x + bend.x*1.65f*pinned;
                    float halfWidth = r.width*.5f*(.92f+.12f*Mathf.Sin(p.y*.24f)*pinned);
                    isWet |= p.y >= r.yMin && p.y < r.yMax && Mathf.Abs(p.x-center) < halfWidth;
                }
                foreach (var pond in campaignPonds) isWet |= PoolK(pond,p.x,p.y) < 1;
                wet[(j-shoreZ)*shoreWidth + i-shoreX] = isWet;
                anyWater |= isWet;
                string surface = dry.TryGetValue(key,out var land) ? land : "meadow";
                if (bridge) surface = "bridge";
                else if (isWet) surface = "water";
                else if (sample == "road") surface = "road";
                unique.Add(new StoryMap.Tile { i=i, j=j, b=surface, s="F" });
            }
            myTiles.Clear(); myTiles.AddRange(unique);
            tileIndex.Clear();
            foreach (var t in unique) tileIndex.Add(Key(t.i,t.j),t);
            // Project the resolved edge cross-section out into scenery. A slight
            // transverse bend leaves the seam at the actual road or water mouth.
            for (int j = minZ - reach; j <= maxZ + reach; j++)
            for (int i = minX - reach; i <= maxX + reach; i++)
            {
                if (i >= minX && i <= maxX && j >= minZ && j <= maxZ) continue;
                int edgeX = Mathf.Clamp(i, minX, maxX);
                int edgeZ = Mathf.Clamp(j, minZ, maxZ);
                int dx = i - edgeX, dz = j - edgeZ;
                // Keep the broad open edge of the large lakes across the corners.
                if (dx == 0 || dz == 0)
                {
                    float d = (Mathf.Abs(dx) + Mathf.Abs(dz)) * map.tile;
                    int bend = Mathf.RoundToInt((1.0f - Mathf.Cos(d * .22f)) * .7f / map.tile);
                    if (dx != 0) edgeZ += dx > 0 ? bend : -bend;
                    else edgeX += dz > 0 ? -bend : bend;
                    edgeX = Mathf.Clamp(edgeX, minX, maxX);
                    edgeZ = Mathf.Clamp(edgeZ, minZ, maxZ);
                }
                int source = (edgeZ - shoreZ) * shoreWidth + edgeX - shoreX;
                bool water = wet[source];
                bool road = TileAt(edgeX, edgeZ) == "road";
                bool bank = false;
                int bankReach = Mathf.CeilToInt(2.4f / map.tile);
                if (!water && !road && (dx == 0 || dz == 0))
                {
                    int stride = dx == 0 ? 1 : shoreWidth;
                    for (int n = 1; n <= bankReach && !bank; n++)
                    {
                        int along = dx == 0 ? edgeX : edgeZ;
                        int lo = dx == 0 ? minX : minZ, hi = dx == 0 ? maxX : maxZ;
                        bank = (along - n >= lo && wet[source - n * stride])
                            || (along + n <= hi && wet[source + n * stride]);
                    }
                }
                if (!water && !road && !bank) continue;
                wet[(j - shoreZ) * shoreWidth + i - shoreX] = water;
                campaignScenery.Add(Key(i, j), new StoryMap.Tile { i = i, j = j, b = water ? "water" : road ? "road" : "meadow", s = "F" });
            }
            if (anyWater) BuildShoreDistance(wet);

            string TileAt(int i, int j) => tileIndex.TryGetValue(Key(i, j), out var tile) ? tile.b : null;
        }

        string CampaignRenderBiome(Vector2 p)
        {
            string biome = TileBiomeAt(p);
            if (biome != null) return biome;
            long key = Key(Mathf.FloorToInt(p.x / map.tile), Mathf.FloorToInt(p.y / map.tile));
            return campaignScenery.TryGetValue(key, out var tile) ? tile.b : null;
        }

        void LevelCampaignFootprint(Rect bounds)
        {
            for (int z = Mathf.FloorToInt((bounds.yMin-2f)/8f); z <= Mathf.FloorToInt((bounds.yMax+2f)/8f); z++)
            for (int x = Mathf.FloorToInt((bounds.xMin-2f)/8f); x <= Mathf.FloorToInt((bounds.xMax+2f)/8f); x++)
            {
                long key = Key(x,z);
                if (!levelFootprints.TryGetValue(key,out var list)) levelFootprints[key] = list = new List<Rect>();
                list.Add(bounds);
            }
        }

        static float DistanceToRect(Vector2 p, Rect r)
        {
            float x = Mathf.Max(0,Mathf.Max(r.xMin-p.x,p.x-r.xMax));
            float z = Mathf.Max(0,Mathf.Max(r.yMin-p.y,p.y-r.yMax));
            return Mathf.Sqrt(x*x+z*z);
        }

        float CampaignAnchorWeight(Vector2 p)
        {
            float weight = 1;
            foreach (var passage in passages)
            {
                var offset = p-passage.P(region);
                float distance = offset.magnitude;
                if (passage.Style(region) == "house")
                {
                    var normal = passage.N(region);
                    distance = TavernYard.LevelGroundDistance(
                        Vector2.Dot(offset,new Vector2(normal.y,-normal.x)),-Vector2.Dot(offset,normal));
                }
                weight = Mathf.Min(weight,Mathf.SmoothStep(0,1,Mathf.InverseLerp(1.7f,5.5f,distance)));
            }
            foreach (var bridge in map.bridgeFootprints)
                weight = Mathf.Min(weight,Mathf.SmoothStep(0,1,Mathf.InverseLerp(.2f,6f,DistanceToRect(p,bridge))));
            return weight;
        }

        void BuildShoreDistance(bool[] wet)
        {
            const float far = 8f;
            float diagonal = map.tile * 1.414214f;
            shore = new float[wet.Length];
            for (int y = 0; y < shoreHeight; y++)
            for (int x = 0; x < shoreWidth; x++)
            {
                int q = y * shoreWidth + x;
                bool edge = x > 0 && wet[q-1] != wet[q] || x+1 < shoreWidth && wet[q+1] != wet[q]
                    || y > 0 && wet[q-shoreWidth] != wet[q] || y+1 < shoreHeight && wet[q+shoreWidth] != wet[q];
                shore[q] = edge ? map.tile*.5f : far;
            }
            for (int direction = 1; direction >= -1; direction -= 2)
            for (int j = 0; j < shoreHeight; j++)
            for (int i = 0; i < shoreWidth; i++)
            {
                int x = direction == 1 ? i : shoreWidth-i-1;
                int y = direction == 1 ? j : shoreHeight-j-1;
                int q = y*shoreWidth+x;
                void Step(int a,int b,float cost)
                {
                    if (a < 0 || a >= shoreWidth || b < 0 || b >= shoreHeight) return;
                    int neighbor = b*shoreWidth+a;
                    if (wet[neighbor] == wet[q]) shore[q] = Mathf.Min(shore[q],shore[neighbor]+cost);
                }
                Step(x-direction,y,map.tile);
                Step(x,y-direction,map.tile);
                Step(x-direction,y-direction,diagonal);
                Step(x+direction,y-direction,diagonal);
            }
            for (int i = 0; i < shore.Length; i++) if (!wet[i]) shore[i] = -shore[i];
        }

        float CampaignShore(Vector2 point)
        {
            if (shore == null) return -8f;
            float x = point.x/map.tile-shoreX-.5f, z = point.y/map.tile-shoreZ-.5f;
            int i = Mathf.FloorToInt(x), j = Mathf.FloorToInt(z);
            if (i < 0 || j < 0 || i+1 >= shoreWidth || j+1 >= shoreHeight) return -8f;
            int q = j*shoreWidth+i;
            return Mathf.Lerp(Mathf.Lerp(shore[q],shore[q+1],x-i),
                Mathf.Lerp(shore[q+shoreWidth],shore[q+shoreWidth+1],x-i),z-j);
        }

        static float ChannelDepth(float shoreDistance) =>
            1.55f * Mathf.SmoothStep(0,1,Mathf.Clamp01(shoreDistance/3.2f));

        float CampaignDepth(Vector2 point)
        {
            string tile = TileBiomeAt(point);
            if (tile == null || tile == "bridge") return 0;
            return ChannelDepth(CampaignShore(point));
        }

        // The same surface feeds the meshes, props, road ribbons and runtime grounding.
        float Relief(Vector2 p)
        {
            if (!outdoor) return 0;

            if (map.authoredLayout)
            {
                float range = Mathf.Max(.72f,map.authoredRelief * 2.4f);
                float elevation = range * (.93f*Mathf.Sin(p.x*.115f+p.y*.13f)
                    + .52f*Mathf.Cos(p.x*.24f-p.y*.18f)
                    + .20f*Mathf.Sin(p.x*.55f)*Mathf.Sin(p.y*.42f));
                foreach (var hill in map.layoutHills)
                    elevation += hill.w * Landform(p,new Vector2(hill.x,hill.y),hill.z,hill.z*.85f);
                float scale = CampaignAnchorWeight(p);
                if (levelFootprints.TryGetValue(Key(Mathf.FloorToInt(p.x/8f),Mathf.FloorToInt(p.y/8f)),out var footprints))
                    foreach (var footprint in footprints)
                        scale = Mathf.Min(scale,Mathf.SmoothStep(0,1,DistanceToRect(p,footprint)*.5f));
                elevation *= scale;
                float signed = CampaignShore(p);
                foreach (var deck in map.bridgeFootprints)
                {
                    if (p.x >= deck.xMin && p.x <= deck.xMax && p.y >= deck.yMin && p.y <= deck.yMax)
                        return .17f;
                }
                if (signed > 0) return CampaignWaterLevel - ChannelDepth(signed);
                if (shore == null) return elevation;
                float bank = CampaignWaterLevel + Mathf.Min(.46f, -signed * .39f);
                float rise = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0, 3.2f, -signed));
                return Mathf.Lerp(bank, Mathf.Max(CampaignWaterLevel + .36f, elevation), rise);
            }

            float x = p.x, z = p.y;
            float height = .87f*Mathf.Sin(x*.135f+z*.103f)
                + .52f*Mathf.Sin(z*.29f-x*.081f)
                + .20f*Mathf.Sin(x*.56f+z*.25f)*Mathf.Sin(z*.47f-x*.31f);
            height += 1.50f*Landform(p,new Vector2(-38,70),10,8);
            height += 1.32f*Landform(p,new Vector2(-19,84),9,7);
            height += .86f*Landform(p,new Vector2(-50,90),7,8);
            height -= 1.58f*Landform(p,new Vector2(-30,58),8,6);
            height -= 1.22f*Landform(p,new Vector2(-16,71),6,9);
            height -= .97f*Landform(p,new Vector2(-45,82),5,4);

            float weight = 1;
            foreach (var portal in passages)
            {
                Vector2 offset = p-portal.P(region);
                float distance = offset.magnitude;
                if (portal.Style(region) == "house")
                {
                    Vector2 normal = portal.N(region);
                    float lateral = Vector2.Dot(offset,new Vector2(normal.y,-normal.x));
                    float forward = -Vector2.Dot(offset,normal);
                    distance = TavernYard.LevelGroundDistance(lateral,forward);
                }
                weight = Mathf.Min(weight,Mathf.SmoothStep(0,1,Mathf.InverseLerp(2f,7.5f,distance)));
            }
            return height*weight;
        }

        static float Landform(Vector2 p, Vector2 center, float rx, float rz)
        {
            float x = (p.x-center.x)/rx, z = (p.y-center.y)/rz;
            float t = Mathf.Max(0,1-x*x-z*z);
            return t*t;
        }

        Vector3 MeadowPoint(Vector2 p, float offset = 0) => L3(p,Relief(p)+offset);

        public Vector3 OnGround(float x, float z)
        {
            var point = new Vector2(origin.x-x,z-origin.z);
            float height = Relief(point);
            if (shore != null && CampaignDepth(point) > 0) height = CampaignWaterLevel;
            return new Vector3(x,origin.y+height,z);
        }

        // The short edges keep the rendered surface within a few centimetres of the height field.
        void ReliefTriangle(MB mesh, Vector2 a, Vector2 b, Vector2 c, int levels, float offset = 0)
        {
            if (levels == 0)
            {
                TriUp(mesh,MeadowPoint(a,offset),MeadowPoint(b,offset),MeadowPoint(c,offset));
                return;
            }
            var ab = (a+b)*.5f;
            var bc = (b+c)*.5f;
            var ca = (c+a)*.5f;
            ReliefTriangle(mesh,a,ab,ca,levels-1,offset);
            ReliefTriangle(mesh,ab,b,bc,levels-1,offset);
            ReliefTriangle(mesh,ca,bc,c,levels-1,offset);
            ReliefTriangle(mesh,ab,bc,ca,levels-1,offset);
        }

        void CampaignWaterTriangle(MB mesh, Vector2 a, Vector2 b, Vector2 c, int levels)
        {
            if (levels > 0)
            {
                var ab = (a + b) * .5f;
                var bc = (b + c) * .5f;
                var ca = (c + a) * .5f;
                CampaignWaterTriangle(mesh, a, ab, ca, levels - 1);
                CampaignWaterTriangle(mesh, ab, b, bc, levels - 1);
                CampaignWaterTriangle(mesh, ca, bc, c, levels - 1);
                CampaignWaterTriangle(mesh, ab, bc, ca, levels - 1);
                return;
            }

            // Clip the horizontal surface to the same sampled shoreline as the bed.
            float da = CampaignShore(a), db = CampaignShore(b), dc = CampaignShore(c);
            if (da <= 0 && db <= 0 && dc <= 0) return;
            if (da > 0 && db > 0 && dc > 0)
            {
                Emit(a, b, c);
                return;
            }
            // Rotate the triangle so A is the only corner on its side of the waterline.
            if ((db > 0) != (dc > 0))
            {
                if ((da > 0) == (dc > 0)) { (a, b, c) = (b, c, a); (da, db, dc) = (db, dc, da); }
                else { (a, b, c) = (c, a, b); (da, db, dc) = (dc, da, db); }
            }
            var abEdge = Vector2.Lerp(a, b, da / (da - db));
            var acEdge = Vector2.Lerp(a, c, da / (da - dc));
            if (da > 0) Emit(a, abEdge, acEdge);
            else { Emit(abEdge, b, c); Emit(abEdge, c, acEdge); }

            void Emit(Vector2 x, Vector2 y, Vector2 z) =>
                TriUp(mesh, L3(x, CampaignWaterLevel), L3(y, CampaignWaterLevel), L3(z, CampaignWaterLevel));
        }

        void CampaignWaterGlyphs(Bounds bounds, int chunkX, int chunkZ, List<Vector3> roots,
            List<Vector2> seeds, List<Vector2> surf)
        {
            const float spacing = .24f, jitter = .045f;
            int x0 = Mathf.CeilToInt((-bounds.max.x - jitter) / spacing);
            int x1 = Mathf.FloorToInt((-bounds.min.x + jitter) / spacing);
            int z0 = Mathf.CeilToInt((bounds.min.z - jitter) / spacing);
            int z1 = Mathf.FloorToInt((bounds.max.z + jitter) / spacing);
            bool large = region.StartsWith("lake_") || campaignPonds.Exists(p => p.rx * p.ry >= 22f);
            for (int j = z0; j <= z1; j++)
            for (int i = x0; i <= x1; i++)
            {
                var point = new Vector2(i * spacing + jitter * (2 * WaterSeed(i, j, 1) - 1),
                    j * spacing + jitter * (2 * WaterSeed(i, j, 2) - 1));
                if (Mathf.FloorToInt(point.x / 10f) != chunkX || Mathf.FloorToInt(point.y / 10f) != chunkZ)
                    continue;
                float distance = CampaignShore(point);
                string surface = CampaignRenderBiome(point);
                if (distance <= .04f || surface == null || surface == "bridge") continue;
                roots.Add(L3(point, CampaignWaterLevel + .012f));
                seeds.Add(new Vector2(1f - Mathf.Clamp01(distance / 3.2f), WaterSeed(i, j, 3)));

                Vector2 direction = Vector2.zero;
                if (large && distance < 3.2f)
                {
                    const float step = .35f;
                    direction = new Vector2(CampaignShore(point - Vector2.right * step) - CampaignShore(point + Vector2.right * step),
                        CampaignShore(point + Vector2.up * step) - CampaignShore(point - Vector2.up * step)).normalized;
                }
                surf.Add(direction);
            }
        }

        static float WaterSeed(int x, int z, uint salt)
        {
            unchecked
            {
                uint h = (uint)x * 374761393u + (uint)z * 668265263u + salt * 2246822519u;
                h = (h ^ (h >> 13)) * 1274126177u;
                return ((h ^ (h >> 16)) & 0x00ffffff) / 16777216f;
            }
        }

        void CampaignRoadPebble(Vector2 tileCenter, System.Random random)
        {
            if (random.NextDouble() > map.tile * map.tile * .57f) return;
            float size = .034f + .034f * (float)random.NextDouble();
            float angle = (float)random.NextDouble() * Mathf.PI * 2;
            var center = tileCenter + new Vector2((float)random.NextDouble() - .5f, (float)random.NextDouble() - .5f) * (map.tile * .62f);
            var peak = MeadowPoint(center, size * .72f);
            var mesh = Block("ROADPEBBLE", center);
            var last = Edge(4);
            for (int i = 0; i < 5; i++)
            {
                var next = Edge(i);
                TriUp(mesh, last, peak, next);
                last = next;
            }

            Vector3 Edge(int i)
            {
                float a = angle + i * Mathf.PI * 2 / 5;
                return MeadowPoint(center + new Vector2(Mathf.Cos(a), Mathf.Sin(a) * .74f) * size, .002f);
            }
        }

        Vector3 MeadowNormal(Vector2 p)
        {
            const float step = .12f;
            float dx = Relief(p+Vector2.right*step)-Relief(p-Vector2.right*step);
            float dz = Relief(p+Vector2.up*step)-Relief(p-Vector2.up*step);
            return new Vector3(dx,step*2,-dz).normalized;
        }

        void MeadowNormals(Mesh mesh, List<Vector3> positions)
        {
            var normals = new Vector3[positions.Count];
            var samples = new Dictionary<Vector2,Vector3>();
            for (int i = 0; i < positions.Count; i++)
            {
                var point = new Vector2(-positions[i].x,positions[i].z);
                if (!samples.TryGetValue(point,out var normal)) samples[point] = normal = MeadowNormal(point);
                normals[i] = normal;
            }
            mesh.normals = normals;
        }

        void MeadowPath(Transform parent, Material mat, Vector2[] line, float width,
            float offset, string label, Material ground = null)
        {
            var origin = parent.localPosition;
            Forest.PathStrip(parent,mat,line,width,offset+.028f,label,ground,
                (x,z) => Relief(new Vector2(-x-origin.x,z+origin.z))-origin.y);
        }
    }
}
