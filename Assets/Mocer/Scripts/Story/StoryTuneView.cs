using System.Collections.Generic;
using Mocer.Garage;
using Mocer.Hud;
using Mocer.Save;
using Mocer.Vehicle;
using UnityEngine;
using UnityEngine.UI;

namespace Mocer.Story
{
    /// <summary>
    /// 1 章の大門に負けたあと、鷲尾の工場で車を仕上げる画面（ストーリーの途中は、ふつうのガレージへ行けないため）。
    /// 客が置いていった中古の部品（StoryChapters.TuneParts）を、半値で買って付ける。お金は賞金から払う。
    /// 左に部品の一覧（名前・半値・付けたか）、下に鷲尾のひとこと（台詞のファイルの「部品_&lt;部品の識別名&gt;」）。
    /// 「これで走る」で Done になる（何も買わなくても進める）。
    /// </summary>
    public class StoryTuneView : MonoBehaviour
    {
        /// <summary>中古の部品の値段の割合（鷲尾が半値で回してくれる）。</summary>
        public const float PriceRate = 0.5f;

        /// <summary>「これで走る」を押したか。</summary>
        public bool Done { get; private set; }

        /// <summary>中古の品 1 つ（部品か、タイヤ）。</summary>
        class Item
        {
            public string id, name, description;
            public long price;
            public bool tire;
        }

        StoryScript script;
        string[] partIds; // 並べる中古の部品（null なら StoryChapters.TuneParts）
        readonly List<Item> parts = new List<Item>();
        readonly List<Button> buttons = new List<Button>();
        Text moneyText, descText, commentText;
        int selected;

        /// <param name="partIds">並べる中古の部品（null なら 1 章からの StoryChapters.TuneParts。3 章の大会の前は ContestTuneParts）</param>
        public static StoryTuneView Show(StoryScript script, string[] partIds = null)
        {
            var go = new GameObject("StoryTuneView");
            var view = go.AddComponent<StoryTuneView>();
            view.script = script ?? new StoryScript();
            view.partIds = partIds;
            view.Build();
            return view;
        }

        /// <summary>中古の値段（半値。100 円単位に切り上げ）。</summary>
        public static long UsedPrice(long newPrice) => (long)Mathf.Ceil(newPrice * PriceRate / 100f) * 100;

        /// <summary>中古の部品の値段。</summary>
        public static long UsedPrice(PartDefinition part) => UsedPrice(part.price);

        /// <summary>id がタイヤ（PartCatalog.Tires）か。</summary>
        static TireCompound TireFor(string id) => PartCatalog.Tires.Find(t => t.id == id);

        /// <summary>もう付けているか（部品は持っているか、タイヤはいまそのタイヤか）。</summary>
        public static bool Owned(PlayerProfile profile, string id) =>
            TireFor(id) != null ? profile.tireCompound == id : profile.ownedParts.Contains(id);

        /// <summary>
        /// 中古の部品（またはタイヤ）を買って付ける（お金が足りない・もう付けている・知らない品なら false）。
        /// 同じ種類の部品は 1 つだけ付く（GarageLogic.Install と同じ）。タイヤは 4 本とも新しくなる（中古だが溝の残ったもの）。
        /// </summary>
        public static bool BuyUsed(PlayerProfile profile, string id)
        {
            TireCompound tire = TireFor(id);
            if (tire != null)
            {
                if (profile.tireCompound == id || !profile.TrySpend(UsedPrice(tire.price))) return false;
                profile.tireCompound = tire.id;
                profile.tires.Clear();
                for (int i = 0; i < 4; i++) profile.tires.Add(new TireState { wear = 0f, temperature = 0f });
                return true;
            }
            PartDefinition part = PartCatalog.Find(id);
            if (part == null || profile.ownedParts.Contains(id)) return false;
            if (!profile.TrySpend(UsedPrice(part))) return false;
            profile.ownedParts.Add(id);
            GarageLogic.Install(profile, id);
            return true;
        }

        void Build()
        {
            foreach (string id in partIds ?? StoryChapters.TuneParts)
            {
                TireCompound t = TireFor(id);
                if (t != null) { parts.Add(new Item { id = t.id, name = "タイヤ（" + t.name + "）", description = t.description, price = t.price, tire = true }); continue; }
                PartDefinition p = PartCatalog.Find(id);
                if (p != null) parts.Add(new Item { id = p.id, name = p.name, description = p.description, price = p.price });
            }
            MenuKit.EnsureEventSystem();
            RectTransform root = MenuKit.CreateCanvas(transform, "StoryTuneCanvas", 200, out _);

            // 場所の名前（左上）
            RectTransform bar = MenuKit.Place(new GameObject("PlaceBar", typeof(RectTransform)), root, 48, 44, 4, 26);
            bar.gameObject.AddComponent<Image>().color = StoryStyle.Accent;
            Text place = MenuKit.Label(root, 62, 40, 700, 34, 20, FontStyle.Bold);
            place.text = "鷲尾の工場 ・ 中古の部品";
            place.color = StoryStyle.TextColor;

            // 部品の一覧（左）
            RectTransform list = MenuKit.Place(new GameObject("List", typeof(RectTransform)), root, 48, 92, 520, 424);
            list.gameObject.AddComponent<Image>().color = StoryStyle.PanelColor;
            moneyText = MenuKit.Label(list, 20, 10, 480, 28, 16, FontStyle.Bold);
            moneyText.color = StoryStyle.Accent;
            for (int i = 0; i < parts.Count; i++)
            {
                int index = i;
                Button b = MenuKit.Button(list, 20, 44 + i * 52, 480, 44, "", () => OnBuy(index), 17);
                buttons.Add(b);
                // 選んでいる部品の説明と鷲尾のひとことを出す（マウスを乗せる・キーで選ぶ）
                var trigger = b.gameObject.AddComponent<UnityEngine.EventSystems.EventTrigger>();
                var entry = new UnityEngine.EventSystems.EventTrigger.Entry { eventID = UnityEngine.EventSystems.EventTriggerType.Select };
                entry.callback.AddListener(_ => Show(index));
                trigger.triggers.Add(entry);
                var hover = new UnityEngine.EventSystems.EventTrigger.Entry { eventID = UnityEngine.EventSystems.EventTriggerType.PointerEnter };
                hover.callback.AddListener(_ => Show(index));
                trigger.triggers.Add(hover);
            }
            Button go = MenuKit.Button(list, 20, 44 + parts.Count * 52 + 8, 480, 44, "これで走る", () => Done = true, 18);
            var all = new List<Selectable>(buttons) { go };
            MenuKit.LinkVertical(all.ToArray());

            // 選んでいる部品の説明（右）
            descText = MenuKit.Label(root, 600, 92, 640, 160, 18);
            descText.color = StoryStyle.TextColor;
            descText.alignment = TextAnchor.UpperLeft;

            // 鷲尾のひとこと（下の会話の箱）
            RectTransform box = MenuKit.Place(new GameObject("Box", typeof(RectTransform)), root, 90, 540, 1100, 140);
            box.gameObject.AddComponent<Image>().color = StoryStyle.PanelColor;
            RectTransform line = MenuKit.Place(new GameObject("Line", typeof(RectTransform)), box, 0, 0, 1100, 2);
            line.gameObject.AddComponent<Image>().color = new Color(StoryStyle.Accent.r, StoryStyle.Accent.g, StoryStyle.Accent.b, 0.8f);
            Text speaker = MenuKit.Label(box, 36, 14, 400, 30, 20, FontStyle.Bold);
            speaker.text = "鷲尾";
            speaker.color = StoryStyle.Accent;
            commentText = MenuKit.Label(box, 36, 50, 1030, 80, 22);
            commentText.alignment = TextAnchor.UpperLeft;
            commentText.color = StoryStyle.TextColor;
            Text hint = MenuKit.Label(root, 90, 694, 1100, 20, 12, FontStyle.Normal, TextAnchor.MiddleRight);
            hint.text = "↑↓ / マウスで選ぶ    Enter / クリックで買って付ける";
            hint.color = StoryStyle.SubColor;

            Refresh();
            Show(0);
            MenuKit.Select(buttons.Count > 0 ? buttons[0] : go);
        }

        void Show(int index)
        {
            if (index < 0 || index >= parts.Count) return;
            selected = index;
            Item p = parts[index];
            descText.text = $"{p.name}\n\n{p.description}\n\n新品 ¥{p.price:N0} → 中古 ¥{UsedPrice(p.price):N0}";
            StorySection s = script.Get("部品_" + p.id);
            commentText.text = s != null && s.lines.Count > 0 ? s.lines[0].text : "";
        }

        void OnBuy(int index)
        {
            Show(index);
            Item p = parts[index];
            PlayerProfile profile = GameProfile.Current;
            if (Owned(profile, p.id)) { commentText.text = "それは、もう付けた。"; return; }
            if (!BuyUsed(profile, p.id)) { commentText.text = "金が足りんな。"; return; }
            GameProfile.Save();
            commentText.text = "付けておいた。";
            Refresh();
        }

        void Refresh()
        {
            PlayerProfile profile = GameProfile.Current;
            moneyText.text = $"所持金 ¥{profile.money:N0}";
            for (int i = 0; i < parts.Count; i++)
            {
                Item p = parts[i];
                bool owned = Owned(profile, p.id);
                buttons[i].GetComponentInChildren<Text>().text = owned ? $"{p.name}    付けた" : $"{p.name}    ¥{UsedPrice(p.price):N0}";
            }
        }
    }
}
