using System.Collections.Generic;
using UnityEngine;

namespace AsciiHero
{
    sealed class StoryCampaign
    {
        internal sealed class Area
        {
            public string id, kind, title;
            public Vector2 spawn;
            public StoryMap map;
        }

        public string yorickArrival;
        public readonly StoryMap story = new StoryMap();
        public readonly List<Area> areas = new List<Area>();
        public readonly List<StoryPassage> passages = new List<StoryPassage>();

        static Vector2 Point(List<object> row, int i = 0) => new Vector2(MiniJson.F(row[i]), MiniJson.F(row[i + 1]));
        static Vector2 Point(Dictionary<string, object> row, string key) => Point(MiniJson.L(row, key));
        static Rect Rectangle(List<object> row, int i) =>
            new Rect(MiniJson.F(row[i]), MiniJson.F(row[i + 1]), MiniJson.F(row[i + 2]), MiniJson.F(row[i + 3]));

        public static StoryCampaign Load()
        {
            var asset = Resources.Load<TextAsset>("Maps/campaign");
            if (asset == null) throw new System.InvalidOperationException("Не найдена карта сюжетной кампании");
            var data = (Dictionary<string, object>)MiniJson.Parse(asset.text);
            var result = new StoryCampaign { yorickArrival = MiniJson.S(data, "yorickArrival") };
            foreach (Dictionary<string, object> entry in MiniJson.L(data, "areas"))
            {
                var area = new Area
                {
                    id = MiniJson.S(entry, "id"),
                    kind = MiniJson.S(entry, "kind"),
                    title = MiniJson.S(entry, "title"),
                    spawn = Point(entry, "spawn"),
                    map = new StoryMap { tile = MiniJson.N(entry, "tile", .5f) }
                };
                var map = area.map;
                map.authoredLayout = true;
                map.layoutSpawn = area.spawn;
                map.interior = area.kind == "interior";
                map.rockOutline = MiniJson.N(entry, "rock") > 0;
                map.authoredRelief = MiniJson.N(entry, "relief");
                foreach (List<object> ground in MiniJson.L(entry, "ground"))
                {
                    var rect = Rectangle(ground, 1);
                    string biome = (string)ground[0];
                    if (biome == "bridge") map.bridgeFootprints.Add(rect);
                    for (int j = Mathf.RoundToInt(rect.yMin / map.tile); j < Mathf.RoundToInt(rect.yMax / map.tile); j++)
                        for (int i = Mathf.RoundToInt(rect.xMin / map.tile); i < Mathf.RoundToInt(rect.xMax / map.tile); i++)
                            map.tiles.Add(new StoryMap.Tile { i = i, j = j, b = biome, s = "F" });
                }
                foreach (List<object> row in MiniJson.L(entry, "walls"))
                    map.walls.Add(new StoryMap.Wall { a = Point(row), b = Point(row, 2) });
                foreach (List<object> row in MiniJson.L(entry, "props"))
                    map.layoutProps.Add(new StoryMap.LayoutProp { kind = (string)row[0], rect = Rectangle(row, 1),
                        yaw = row.Count > 5 ? MiniJson.F(row[5]) : 0 });
                foreach (List<object> row in MiniJson.L(entry, "hills"))
                    map.layoutHills.Add(new Vector4(MiniJson.F(row[0]), MiniJson.F(row[1]), MiniJson.F(row[2]), MiniJson.F(row[3])));
                foreach (List<object> row in MiniJson.L(entry, "sections"))
                    map.chunkNames.Add(new KeyValuePair<Rect, string>(Rectangle(row, 1), (string)row[0]));
                foreach (List<object> arena in MiniJson.L(entry, "arenas"))
                    map.circles.Add(new StoryMap.Circle { c = Point(arena), r = MiniJson.F(arena[2]), b = "cave" });
                foreach (List<object> row in MiniJson.L(entry, "ents"))
                {
                    var e = new StoryMap.Ent { id = (string)row[0], type = (string)row[1], name = (string)row[2],
                        p = Point(row, 3), location = area.id, height = row.Count > 5 ? MiniJson.F(row[5]) : 0,
                        note = row.Count > 6 ? (string)row[6] : "", model = row.Count > 7 ? (string)row[7] : null };
                    map.ents.Add(e);
                    result.story.ents.Add(e);
                }
                result.areas.Add(area);
            }

            var titles = new Dictionary<string, string>();
            foreach (var area in result.areas) titles.Add(area.id, area.title);
            foreach (List<object> link in MiniJson.L(data, "links"))
            {
                result.passages.Add(new StoryPassage
                {
                    from = (string)link[0], to = (string)link[1], styleA = (string)link[2], styleB = (string)link[3],
                    titleA = titles[(string)link[0]], titleB = titles[(string)link[1]],
                    pA = Point(link, 4), nA = Point(link, 6), pB = Point(link, 8), nB = Point(link, 10),
                    radius = MiniJson.F(link[12], 1.05f), defeatBoss = link.Count > 13 && link[13] is bool gate && gate
                });
            }
            return result;
        }
    }
}
