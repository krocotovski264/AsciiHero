using System;
using UnityEngine;

namespace AsciiHero
{
    public partial class Game
    {
        sealed class PocketItem
        {
            public string title, icon, description;
            public float scroll;
        }

        PocketItem pocketItem;
        GUIStyle pocketTitleStyle, pocketTextStyle, pocketItemIconStyle;
        int lastPocketScrollFrame = -1;

        static string PocketIcon(string key)
        {
            if (ReadFish(key, out _, out _)) return FishIcon;
            if (ITEM_ICONS.TryGetValue(key, out var icon)) return icon;
            if (key.StartsWith("Письмо", StringComparison.Ordinal) || key.StartsWith("Запис", StringComparison.Ordinal))
                return ITEM_ICONS["Записка о Большой Крысе"];
            return key.Length > 0 ? key.Substring(0, 1) : "?";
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
            if (note != null) detail.icon = ITEM_ICONS["Записка о Большой Крысе"];
            pocketItem = detail;
        }

        void DrawPocketItemIcon(Rect r)
        {
            int fs = Mathf.Clamp(Mathf.RoundToInt(Mathf.Min(r.width / 9f, r.height / 5f)), 11, 55);
            if (pocketItemIconStyle == null || pocketItemIconStyle.fontSize != fs)
            {
                pocketItemIconStyle = new GUIStyle(sMono) {
                    alignment = TextAnchor.MiddleCenter, fontSize = fs, wordWrap = false, richText = false
                };
                pocketItemIconStyle.normal.textColor = new Color(.87f,.79f,1f);
            }
            GUI.Label(r, pocketItem.icon, pocketItemIconStyle);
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
            float bw = Mathf.Min(105*k, rect.width*.40f);
            var back = new Rect(rect.xMax-bw, rect.y, bw, 27*k);
            if (live && Button(back, "← НАЗАД", false, sSmallBtn())) { pocketItem = null; return; }
            float top = back.yMax + 6*k;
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
