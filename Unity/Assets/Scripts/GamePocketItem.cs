using System;
using UnityEngine;

namespace AsciiHero
{
    public partial class Game
    {
        sealed class PocketItem
        {
            public string title, description;
            public int icon;
            public float scroll;
        }

        PocketItem pocketItem;
        GUIStyle pocketTitleStyle, pocketTextStyle;
        bool pocketItemOpen;
        float pocketItemTime;
        Texture2D pocketIcons;
        int lastPocketScrollFrame = -1;

        static int PocketIcon(string key)
        {
            if (ReadFish(key, out var fish, out _)) return 8 + System.Array.IndexOf(fishSpecies, fish);
            switch (key)
            {
                case "Записи без подписи": return 0;
                case "Записка о Большой Крысе": return 1;
                case "Письмо мёртвого рыцаря": return 2;
                case "Шлем крысолюдов": return 3;
                case "Драгоценности": return 4;
                case "Бутыль крысиного пойла": return 5;
                case "Вещица из трактира": return 6;
                case "Череп Ёрика": return 7;
                default:
                    if (key.StartsWith("Письмо", StringComparison.Ordinal)) return 2;
                    if (key.StartsWith("Запис", StringComparison.Ordinal)) return 0;
                    return 13;
            }
        }

        static Rect PocketAnimatedRect(Rect rect, float scale, float offset)
        {
            var size = rect.size * scale;
            var at = rect.center + Vector2.up*offset - size*.5f;
            return new Rect(at, size);
        }

        void DrawPocketIcon(Rect r, int icon, float opacity, float size)
        {
            if (pocketIcons == null) pocketIcons = Resources.Load<Texture2D>("Inventory/icons");
            if (pocketIcons == null) return;
            float side = Mathf.Min(r.width,r.height)*size;
            var bounds = new Rect(r.center.x-side*.5f,r.center.y-side*.5f,side,side);
            var src = new Rect(icon%4*.25f, (3-icon/4)*.25f, .25f, .25f);
            var old = GUI.color;
            GUI.color = new Color(1,1,1,opacity);
            GUI.DrawTextureWithTexCoords(bounds, pocketIcons, src);
            GUI.color = old;
        }

        void SelectPocketItem(string item, string note = null)
        {
            var detail = new PocketItem { title = item, icon = PocketIcon(item), description = note };
            if (ReadFish(item, out var species, out int weight))
            {
                detail.title = species.name;
                string[] rare = { "Обычная", "Необычная", "Редкая", "Очень редкая" };
                int copper = Mathf.Max(1, Mathf.RoundToInt(weight * species.copperPerKilo / 1000f));
                detail.description = "Вес   " + (weight / 1000f).ToString("0.00", System.Globalization.CultureInfo.GetCultureInfo("ru-RU")) +
                    " кг\nРедкость   " + rare[species.rarity] + "\nПримерная цена   " + copper + " мед.\n\n" + species.description;
            }
            else if (detail.description == null)
            {
                if (storyCampaign != null)
                    foreach (var source in storyCampaign.story.ents)
                        if (source.name == item && !string.IsNullOrWhiteSpace(source.note))
                        {
                            detail.description = source.note;
                            break;
                        }
                if (detail.description == null)
                {
                    switch (item)
                    {
                        case "Записка о Большой Крысе":
                            detail.description = "На клочке бумаги — предупреждение о Большой Крысе. Она держит пещеру под охраной. Пока она жива, путь из пещеры закрыт.";
                            break;
                        case "Письмо мёртвого рыцаря":
                            detail.description = "Чернила расплылись. Можно разобрать несколько слов: «Если найдёте нас на поляне, передайте остальным — мы не успели вернуться».";
                            break;
                        case "Шлем крысолюдов":
                            detail.description = "Трофей   ·   головной убор\n\nТяжёлый шлем, подогнанный под широкую морду крысолюда.";
                            break;
                        case "Драгоценности":
                            detail.description = "Трофей   ·   ценность для торговца\n\nНесколько камней в простой оправе.";
                            break;
                        case "Бутыль крысиного пойла":
                            detail.description = "Трофей   ·   напиток\n\nБутыль пахнет кислым суслом и сырой древесиной.";
                            break;
                        default:
                            detail.description = "Предмет из походной сумки.";
                            break;
                    }
                }
            }
            pocketItem = detail;
            pocketItemOpen = true;
        }

        void DrawPocketItem(Rect rect, bool live)
        {
            int font = Mathf.Max(9, Mathf.RoundToInt(13*k));
            if (pocketTextStyle == null || pocketTextStyle.fontSize != font)
            {
                pocketTextStyle = new GUIStyle(sSmall) {
                    alignment = TextAnchor.UpperLeft, fontSize = font, wordWrap = true, richText = true
                };
                pocketTextStyle.normal.textColor = new Color(.86f,.83f,.93f);
                pocketTitleStyle = new GUIStyle(pocketTextStyle) { fontSize = font + 2, fontStyle = FontStyle.Bold };
            }
            float top = rect.y + 7*k;
            float headingHeight = pocketTitleStyle.CalcHeight(new GUIContent(pocketItem.title), rect.width);
            GUI.Label(new Rect(rect.x, top, rect.width, headingHeight), pocketItem.title, pocketTitleStyle);
            var body = new Rect(rect.x, top + headingHeight + 10*k, rect.width, Mathf.Max(1, rect.yMax - top - headingHeight - 10*k));
            float th = pocketTextStyle.CalcHeight(new GUIContent(pocketItem.description), body.width);
            if (live && lastPocketScrollFrame != Time.frameCount)
            {
                lastPocketScrollFrame = Time.frameCount;
                foreach (var pt in InputHub.active.Values)
                    if (pt.owner == "ui" && body.Contains(pt.start)) pocketItem.scroll -= pt.Delta.y;
                pocketItem.scroll -= InputHub.scroll * 23*k;
            }
            pocketItem.scroll = Mathf.Clamp(pocketItem.scroll, 0, Mathf.Max(0, th - body.height));
            GUI.BeginGroup(body);
            GUI.Label(new Rect(0, -pocketItem.scroll, body.width, th + 5), pocketItem.description, pocketTextStyle);
            GUI.EndGroup();
            if (th > body.height)
            {
                float bar = body.height * body.height / th;
                Fill(new Rect(body.xMax+4*k, body.y + (body.height-bar)*pocketItem.scroll/(th-body.height), 2*k, bar),
                    new Color(.58f,.48f,.71f,.7f));
            }
        }
    }
}
