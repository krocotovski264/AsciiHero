using System.Collections.Generic;
using UnityEngine;

namespace AsciiHero
{
    public partial class StoryLocation
    {
        struct MapProp
        {
            public Bounds bounds;
            public Color32 color;
            public bool foliage, backdrop;
        }

        readonly List<MapProp> mapProps = new List<MapProp>();
        readonly List<MeshFilter> mapPaths = new List<MeshFilter>();

        // Capture layout before story actors and pickups are spawned. Cull and cutaway state do not affect it.
        internal void CaptureMapLayout()
        {
            if (map.ratMaze != null) return; // Hidden traps and moving props must not leak onto the map.
            foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                string name = renderer.name;
                Material mat = renderer.sharedMaterial;
                if (mat == null || name == "Ground" || name == "Rock" ||
                    (renderer.gameObject.layer == GlyphLayer.LAYER && name != "Leaves")) continue;

                bool skip = false, innRoof = false, backdrop = false;
                for (var t = renderer.transform.parent; t != null && t != root.transform; t = t.parent)
                {
                    if (t.name.StartsWith("WallLow") || t.name == "Meadow butterflies") { skip = true; break; }
                    if (t.name == "inn") innRoof = true;
                    if (t.name == "WoodlandBackdrop") backdrop = true;
                }
                if (skip || name == "Road pebbles" || shore != null && name == "Water" ||
                    mat.name.StartsWith("FLOOR") || mat.name.StartsWith("CAVEFLOOR")) continue;

                int kind = 8;
                Color color = mat.HasProperty("_Color") ? mat.color : Mats.Hex(0xb28b5c);
                bool foliage = name == "Leaves" || mat.name.StartsWith("LEAF");
                if (foliage) { kind = name == "Leaves" ? 5 : 6; color = Mats.Hex(kind == 5 ? 0x54854au : 0x668846u); }
                else if (name == "Courtyard pool" || name == "Water" || mat.name.StartsWith("WATER"))
                { kind = 3; color = Mats.Hex(0x5c9aab); }
                else if (mat.name.StartsWith("ROAD") || mat.name.StartsWith("MUD") || name == "Courtyard foundation")
                {
                    var filter = renderer.GetComponent<MeshFilter>();
                    if (filter != null && filter.sharedMesh != null) mapPaths.Add(filter);
                    continue;
                }
                else if (mat.name.StartsWith("ROCK") || mat.name.StartsWith("WETROCK") || name == "HoleRock")
                { kind = 7; color = Mats.Hex(0x8e8990); }
                else if (innRoof) { kind = 11; color = Color.Lerp(color,Mats.Hex(0xd6a168),.54f); }
                else color = Color.Lerp(color,Mats.Hex(0xb89c79),.31f);

                Color32 ink = color;
                ink.a = (byte)(kind*16);
                mapProps.Add(new MapProp { bounds=renderer.bounds,color=ink,foliage=foliage,backdrop=backdrop });
            }
            // Draw the larger surfaces first so small yard and furnishing details remain visible.
            mapProps.Sort((a,b) => (b.bounds.size.x*b.bounds.size.z).CompareTo(a.bounds.size.x*a.bounds.size.z));
        }

        internal Texture2D DrawLocationMap(out Rect world)
        {
            const float density = 5f, forestRim = 5.5f;
            var area = WorldRect;
            if (outdoor && map.authoredLayout)
                area = Rect.MinMaxRect(origin.x - campaignGroundBounds.xMax, origin.z + campaignGroundBounds.yMin,
                    origin.x - campaignGroundBounds.xMin, origin.z + campaignGroundBounds.yMax);
            if (outdoor)
            {
                area = Rect.MinMaxRect(area.xMin - forestRim, area.yMin - forestRim,
                    area.xMax + forestRim, area.yMax + forestRim);
            }
            world = area;
            int width = Mathf.Clamp(Mathf.CeilToInt(area.width*density),4,1024);
            int height = Mathf.Clamp(Mathf.CeilToInt(area.height*density),4,1024);
            float stepX = area.width/width, stepZ = area.height/height;
            var pixels = new Color32[width*height];
            var elevations = outdoor ? new float[pixels.Length] : null;

            int X(float x) => Mathf.FloorToInt((x-area.xMin)/stepX);
            int Z(float z) => Mathf.FloorToInt((z-area.yMin)/stepZ);
            Vector2 Sample(int i,int j) => new Vector2(area.xMin+(i+.5f)*stepX,area.yMin+(j+.5f)*stepZ);
            Color32 Ink(uint hex, int kind)
            {
                Color32 ink = Mats.Hex(hex);
                ink.a = (byte)(16*kind);
                return ink;
            }

            for (int j = 0; j < height; j++)
                for (int i = 0; i < width; i++)
                {
                    int index = j*width+i;
                    var p = Sample(i,j);
                    var local = new Vector3(p.x,origin.y,p.y)-origin;
                    var m = new Vector2(-local.x,local.z);
                    string biome = BiomeAt(m);
                    if (outdoor)
                    {
                        elevations[index] = Relief(m);
                        if (InTavernYard(local)) pixels[index] = Ink(0x79674a,1);
                        else if (biome != "bridge" && (shore != null ? CampaignShore(m) > 0 : biome == "water" || InWater(local.x,local.z))) pixels[index] = Ink(0x5c9aab,3);
                        else if (biome == "road" || biome == "bridge") pixels[index] = Ink(0xb99967,4);
                        else if (biome == "forest") pixels[index] = Ink(0x356344,5);
                        else if (biome == "sand") pixels[index] = Ink(0x9f8963,1);
                        else if (biome != null) pixels[index] = Ink(0x497042,2);
                        else if (LabAt(m.x,m.y) == 1 && -SdfAt(m.x,m.y) <= forestRim && !campaignScenery.ContainsKey(Key(Mathf.FloorToInt(m.x/map.tile), Mathf.FloorToInt(m.y/map.tile)))) pixels[index] = Ink(0x294a31,5);
                    }
                    else if (inn != null && area.Contains(p)) pixels[index] = Ink(0x715740,1);
                    else if (biome != null) pixels[index] = InWater(local.x,local.z) ? Ink(0x527c9b,3) : Ink(0x514b55,1);
                    else if (SdfAt(m.x,m.y) > -1.5f) pixels[index] = Ink(0x6a6670,9);
                }

            if (outdoor)
                for (int j = 1; j < height-1; j++)
                    for (int i = 1; i < width-1; i++)
                    {
                        int index = j*width+i;
                        var c = pixels[index];
                        if (c.a == 0) continue;
                        float h = elevations[index], east = elevations[index+1], north = elevations[index-width];
                        float shade = Mathf.Clamp(1f+h*.09f+(north-east)*1.2f,.62f,1.32f);
                        int contour = Mathf.FloorToInt(h/.55f);
                        if (contour != Mathf.FloorToInt(east/.55f) || contour != Mathf.FloorToInt(north/.55f)) shade *= .82f;
                        pixels[index] = new Color32((byte)(c.r*shade),(byte)(c.g*shade),(byte)(c.b*shade),c.a);
                    }

            // Use the real road meshes so branches and tracks follow the scene exactly.
            foreach (var path in mapPaths)
            {
                var mesh = path.sharedMesh;
                var vertices = mesh.vertices;
                var indices = mesh.triangles;
                var matrix = path.transform.localToWorldMatrix;
                var points = new Vector2[vertices.Length];
                for (int i = 0; i < points.Length; i++)
                {
                    var v = matrix.MultiplyPoint3x4(vertices[i]);
                    points[i] = new Vector2(v.x,v.z);
                }
                var ink = Ink(path.name == "Courtyard foundation" ? 0x79674au : 0xb99967u,4);
                for (int i = 0; i < indices.Length; i += 3)
                {
                    var a = points[indices[i]];
                    var b = points[indices[i+1]];
                    var c = points[indices[i+2]];
                    int x0 = Mathf.Max(0,X(Mathf.Min(a.x,Mathf.Min(b.x,c.x))));
                    int x1 = Mathf.Min(width-1,X(Mathf.Max(a.x,Mathf.Max(b.x,c.x))));
                    int z0 = Mathf.Max(0,Z(Mathf.Min(a.y,Mathf.Min(b.y,c.y))));
                    int z1 = Mathf.Min(height-1,Z(Mathf.Max(a.y,Mathf.Max(b.y,c.y))));
                    float Cross(Vector2 u,Vector2 v) => u.x*v.y-u.y*v.x;
                    if (Mathf.Abs(Cross(b-a,c-a)) < 1e-7f) continue;
                    for (int j = z0; j <= z1; j++)
                        for (int k = x0; k <= x1; k++)
                        {
                            var q = Sample(k,j);
                            float ab = Cross(b-a,q-a), bc = Cross(c-b,q-b), ca = Cross(a-c,q-c);
                            if ((ab >= 0 && bc >= 0 && ca >= 0) || (ab <= 0 && bc <= 0 && ca <= 0))
                                pixels[j*width+k] = ink;
                        }
                }
            }

            foreach (var prop in mapProps)
            {
                var b = prop.bounds;
                float rx = Mathf.Max(stepX*.69f,b.extents.x), rz = Mathf.Max(stepZ*.69f,b.extents.z);
                for (int j = Mathf.Max(0,Z(b.center.z-rz)); j <= Mathf.Min(height-1,Z(b.center.z+rz)); j++)
                    for (int i = Mathf.Max(0,X(b.center.x-rx)); i <= Mathf.Min(width-1,X(b.center.x+rx)); i++)
                    {
                        Vector2 p = Sample(i,j);
                        float dx = (p.x-b.center.x)/rx, dz = (p.y-b.center.z)/rz;
                        if (prop.foliage && dx*dx+dz*dz > 1f) continue;
                        if (prop.backdrop && -SdfAt(origin.x - p.x, p.y - origin.z) > forestRim) continue;
                        pixels[j*width+i] = prop.color;
                    }
            }

            var texture = new Texture2D(width,height,TextureFormat.RGBA32,false) {
                name="Location map", filterMode=FilterMode.Point, wrapMode=TextureWrapMode.Clamp
            };
            texture.SetPixels32(pixels);
            texture.Apply(false,true);
            return texture;
        }
    }
}
