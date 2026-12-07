using System.Collections.Generic;
using Mocer.Hud;
using Mocer.Save;
using Mocer.Vehicle;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Mocer.Garage
{
    /// <summary>
    /// ガレージの画面。再生を始めたときに、このスクリプトが画面の部品を作る。
    ///  ・左: 項目（パーツの種類・タイヤ・セッティング・コースへ）
    ///  ・中央: 選んだ項目の中身（買う・付ける・調整する）
    ///  ・右下: いまの車の性能
    /// マウスでクリックするほか、キーボードの矢印キーと Enter、ゲームパッドの十字キーと A でも操作できる。
    /// </summary>
    public class GarageUI : MonoBehaviour
    {
        public GarageController garage;

        enum Tab { Parts, Tires, Tuning, Courses, Cars, Looks }

        static readonly Color PanelColor = new Color(0.05f, 0.06f, 0.08f, 0.82f);
        static readonly Color ButtonColor = new Color(0.22f, 0.25f, 0.3f, 1f);
        static readonly Color SelectedColor = new Color(0.85f, 0.25f, 0.2f, 1f);
        static readonly Color Green = new Color(0.45f, 0.95f, 0.55f);
        static readonly Color Grey = new Color(0.55f, 0.57f, 0.6f);

        Font font;
        Canvas canvas;
        RectTransform contentPanel;
        RectTransform content; // 中身の欄の「いまのページ」。切り替えるたびに作り直す
        Text header, stats, toast;
        GameObject toastPanel;
        readonly List<(Button button, Tab tab, PartCategory category)> tabButtons = new List<(Button, Tab, PartCategory)>();
        Tab tab = Tab.Parts;
        PartCategory category = PartCategory.Engine;
        string carGrade; // クルマの画面で見ている区分（「はじめ」「中」）。null なら、いま乗っている車の区分

        /// <summary>画面のCanvas（テストで撮影するときに使う）。</summary>
        public Canvas Canvas => canvas;

        /// <summary>中身の欄の右端（基準の画面 1280×720 での位置）。ここより右に車を映す。</summary>
        public const float ContentRight = 640f;

        /// <summary>画面の大きさに対する、メニューの拡大率（CanvasScaler と同じ計算）。</summary>
        public static float CanvasScale(float width, float height)
        {
            float logWidth = Mathf.Log(width / 1280f, 2f);
            float logHeight = Mathf.Log(height / 720f, 2f);
            return Mathf.Pow(2f, Mathf.Lerp(logWidth, logHeight, 0.5f));
        }

        void Start()
        {
            Build();
            garage.Changed += OnGarageChanged;
            ShowParts(PartCategory.Engine);
            if (EventSystem.current != null && tabButtons.Count > 0)
                EventSystem.current.SetSelectedGameObject(tabButtons[0].button.gameObject);
        }

        void OnDestroy()
        {
            if (garage != null) garage.Changed -= OnGarageChanged;
        }

        void Update()
        {
            toastPanel.SetActive(GameMessages.Visible);
            if (GameMessages.Visible)
            {
                toast.text = GameMessages.Text;
                toast.color = GameMessages.Color;
            }
        }

        // ---- 切り替え -------------------------------------------------------------

        public void ShowParts(PartCategory c)
        {
            tab = Tab.Parts;
            category = c;
            Refresh();
        }

        public void ShowTires() { tab = Tab.Tires; Refresh(); }
        public void ShowTuning() { tab = Tab.Tuning; Refresh(); }
        public void ShowCourses() { tab = Tab.Courses; Refresh(); }
        public void ShowCars() { tab = Tab.Cars; Refresh(); }
        public void ShowLooks() { tab = Tab.Looks; Refresh(); }

        /// <summary>
        /// 車の性能が変わったとき。セッティングの画面では、動かしている最中のスライダーを作り直さないよう、
        /// 性能と所持金の表示だけを更新する。
        /// </summary>
        void OnGarageChanged()
        {
            if (tab == Tab.Tuning)
            {
                header.text = $"ガレージ   所持金 ¥{garage.Profile.money:N0}";
                stats.text = StatsText();
            }
            else
            {
                Refresh();
            }
        }

        /// <summary>中身と性能の表示を作り直す。</summary>
        public void Refresh()
        {
            if (content == null) return;
            PlayerProfile profile = garage.Profile;
            header.text = $"ガレージ   所持金 ¥{profile.money:N0}";
            stats.text = StatsText();
            foreach (var t in tabButtons)
            {
                bool selected = t.tab == tab && (tab != Tab.Parts || t.category == category);
                t.button.GetComponent<Image>().color = selected ? SelectedColor : ButtonColor;
            }

            // キーボードやゲームパッドで中身のボタンを選んでいたら、作り直したあとも同じ位置のボタンを選ぶ
            int selectedIndex = -1;
            GameObject focused = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
            if (focused != null && focused.transform.IsChildOf(content))
                selectedIndex = System.Array.IndexOf(content.GetComponentsInChildren<Selectable>(), focused.GetComponent<Selectable>());

            Destroy(content.gameObject);
            content = NewPage();
            switch (tab)
            {
                case Tab.Parts: BuildParts(); break;
                case Tab.Tires: BuildTires(); break;
                case Tab.Tuning: BuildTuning(); break;
                case Tab.Cars: BuildCars(); break;
                case Tab.Looks: BuildLooks(); break;
                default: BuildCourses(); break;
            }

            if (selectedIndex >= 0)
            {
                Selectable[] items = content.GetComponentsInChildren<Selectable>();
                GameObject next = null;
                for (int i = Mathf.Min(selectedIndex, items.Length - 1); i >= 0 && next == null; i--)
                    if (items[i].interactable) next = items[i].gameObject;
                if (next == null) next = TabButtonFor(tab, category);
                EventSystem.current.SetSelectedGameObject(next);
            }
        }

        GameObject TabButtonFor(Tab t, PartCategory c)
        {
            foreach (var b in tabButtons)
                if (b.tab == t && (t != Tab.Parts || b.category == c)) return b.button.gameObject;
            return tabButtons.Count > 0 ? tabButtons[0].button.gameObject : null;
        }

        /// <summary>中身の欄に、空のページを作る。</summary>
        RectTransform NewPage()
        {
            var go = new GameObject("Page", typeof(RectTransform));
            go.layer = 5;
            var rt = (RectTransform)go.transform;
            rt.SetParent(contentPanel, false);
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.pivot = new Vector2(0f, 1f);
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            return rt;
        }

        /// <summary>
        /// タイヤが交換どき（8割以上減った）なら、赤い字の「交換どき」。そうでなければ空。
        /// すり減ったタイヤは、使い切るとグリップが新品の 65% まで落ちて、とても滑りやすくなるため。
        /// </summary>
        string ReplaceSoonNote()
        {
            return 1f - garage.TireRemaining() >= TireShop.ReplaceSoonWear ? "  <color=#ff6a55>交換どき</color>" : "";
        }

        string StatsText()
        {
            var spec = garage.CurrentSpec;
            if (spec == null) return "";
            float power = CarStats.PeakPower(spec, out float atRpm);
            TireCompound tire = PartCatalog.FindTire(garage.Profile.tireCompound);
            return $"<b>{spec.displayName}</b>（{spec.drivetrain?.LayoutName ?? "FR"}）\n" +
                   $"最高出力  {power:0} PS（{atRpm:0} rpm）\n" +
                   $"最大トルク  {CarStats.PeakTorque(spec):0} N·m\n" +
                   $"車重  {spec.body.mass:0} kg（{CarStats.PowerToWeight(spec):0.00} kg/PS）\n" +
                   $"タイヤ  {tire.name}（残り {garage.TireRemaining() * 100f:0}%）{ReplaceSoonNote()}\n" +
                   $"グリップ  {CarStats.Grip(spec):0.00}   切れ角  {spec.steering.maxAngleDeg:0}°\n" +
                   $"ブレーキ  {spec.brakes.maxTorque:0} N·m   ファイナル {spec.gearbox.finalDrive:0.00}\n" +
                   $"ダウンフォース  前 {spec.aero.downforceFront:0.00} / 後 {spec.aero.downforceRear:0.00}";
        }

        // ---- 中身 ----------------------------------------------------------------

        void BuildParts()
        {
            PlayerProfile profile = garage.Profile;
            float y = 8f;
            Label(content, 12, y, 400, 26, 18, FontStyle.Bold).text = PartCatalog.CategoryName(category);
            y += 34f;
            bool anyInstalled = GarageLogic.HasCategory(profile, category);
            RectTransform normal = Row(content, y, 44);
            Label(normal, 10, 4, 260, 36, 14).text = anyInstalled ? "ノーマル（パーツを外す）" : "ノーマル（いまはパーツなし）";
            if (anyInstalled) ButtonAt(normal, 300, 6, 110, 32, "外す", () => garage.Uninstall(category));
            else Label(normal, 300, 6, 110, 32, 14, FontStyle.Bold, TextAnchor.MiddleCenter).text = "装着中";
            y += 52f;

            if (category == PartCategory.Turbo && garage.BaseSpec != null && !garage.BaseSpec.engine.turbo)
            {
                Text note = Label(content, 12, y + 4, 400, 40, 13);
                note.horizontalOverflow = HorizontalWrapMode.Wrap;
                note.text = "このクルマはターボではないので、タービンのパーツは付けられません。";
                note.color = Grey;
                return;
            }
            foreach (PartDefinition p in PartCatalog.InCategory(category))
            {
                RectTransform row = Row(content, y, 84);
                Label(row, 10, 4, 290, 22, 15, FontStyle.Bold).text = $"Lv{p.level}  {p.name}";
                Label(row, 10, 26, 290, 20, 13).text = $"¥{p.price:N0}";
                Text desc = Label(row, 10, 48, 396, 34, 12);
                desc.horizontalOverflow = HorizontalWrapMode.Wrap;
                desc.text = p.description;
                desc.color = Grey;
                bool owned = profile.ownedParts.Contains(p.id);
                bool installed = GarageLogic.IsInstalled(profile, p.id);
                if (installed)
                {
                    Text t = Label(row, 300, 8, 106, 34, 14, FontStyle.Bold, TextAnchor.MiddleCenter);
                    t.text = "装着中";
                    t.color = Green;
                }
                else if (owned) ButtonAt(row, 300, 8, 106, 34, "付ける", () => garage.InstallPart(p.id));
                else
                {
                    Button b = ButtonAt(row, 300, 8, 106, 34, "買う", () => garage.BuyPart(p.id));
                    if (profile.money < p.price) b.GetComponent<Image>().color = new Color(0.3f, 0.2f, 0.2f);
                }
                y += 92f;
            }
        }

        void BuildTires()
        {
            PlayerProfile profile = garage.Profile;
            float y = 8f;
            Label(content, 12, y, 400, 26, 18, FontStyle.Bold).text = "タイヤ（4本ひと組・新品に交換）";
            y += 34f;
            foreach (TireCompound c in PartCatalog.Tires)
            {
                RectTransform row = Row(content, y, 84);
                bool current = profile.tireCompound == c.id;
                Label(row, 10, 4, 290, 22, 15, FontStyle.Bold).text = current ? $"{c.name}（いま履いている・残り {garage.TireRemaining() * 100f:0}%）" : c.name;
                Label(row, 10, 26, 290, 20, 13).text = $"¥{c.price:N0}";
                Text desc = Label(row, 10, 48, 396, 34, 12);
                desc.horizontalOverflow = HorizontalWrapMode.Wrap;
                desc.text = c.description;
                desc.color = Grey;
                Button b = ButtonAt(row, 300, 8, 106, 34, current ? "新品にする" : "履き替える", () => garage.BuyTires(c.id));
                if (profile.money < c.price) b.GetComponent<Image>().color = new Color(0.3f, 0.2f, 0.2f);
                y += 92f;
            }
        }

        void BuildTuning()
        {
            PlayerProfile profile = garage.Profile;
            float y = 8f;
            Label(content, 12, y, 400, 26, 18, FontStyle.Bold).text = "セッティング（無料・いつでも変えられる）";
            y += 34f;
            foreach (var r in TuningSetup.Ranges)
            {
                if (r.field == nameof(TuningSetup.launchRpm))
                {
                    BuildLaunchRpmRow(profile, r.label, y);
                    y += 36f;
                    continue;
                }
                bool enabled = GarageLogic.CanTune(profile, r.field);
                float value = profile.tuning.Get(r.field);
                // LSD の項目が「パーツの値のまま」（負の値）なら、いまの性能データの値を出す
                if (value < r.min) value = CurrentLsd(r.field, r.min);
                PartCategory? need = TuningSetup.RequiredPart(r.field);
                Text label = Label(content, 12, y, 150, 30, 13);
                label.text = enabled ? r.label : $"{r.label}\n（{PartCatalog.CategoryName(need.Value)}が必要）";
                label.color = enabled ? Color.white : Grey;
                Text valueText = Label(content, 340, y, 74, 30, 13, FontStyle.Normal, TextAnchor.MiddleRight);
                valueText.color = enabled ? Color.white : Grey;
                valueText.text = FormatValue(value, r.unit);
                string field = r.field, unit = r.unit;
                Slider slider = SliderAt(content, 160, y + 6, 175, r.min, r.max, value, v =>
                {
                    valueText.text = FormatValue(v, unit);
                    garage.SetTuning(field, v);
                });
                slider.interactable = enabled;
                if (!enabled)
                {
                    slider.fillRect.GetComponent<Image>().color = new Color(0.45f, 0.47f, 0.5f, 0.6f);
                    slider.handleRect.GetComponent<Image>().color = new Color(0.5f, 0.52f, 0.55f);
                }
                y += 36f;
            }
            ButtonAt(content, 12, y + 6, 180, 36, "初期値に戻す", () => { garage.ResetTuning(); Refresh(); });
        }

        /// <summary>
        /// 「発進の回転」（ローンチコントロール）の行。ふつうの項目と違い、
        /// スライダーの右の端（その車の回転の上限）を「使わない」にする。右へ動かすほど高い回転で待ち、
        /// 右の端まで動かすと、これまでどおり回転の上限まで回る。値は 100rpm 刻み。
        /// </summary>
        void BuildLaunchRpmRow(PlayerProfile profile, string labelText, float y)
        {
            // その車（パーツ込み）の回転の上限。エンジンのパーツで上限が上がると、右の端も伸びる
            float redline = garage.CurrentSpec != null ? garage.CurrentSpec.engine.redlineRpm : TuningSetup.LaunchRpmMax;
            float max = Mathf.Clamp(Mathf.Floor(redline / 100f) * 100f, TuningSetup.LaunchRpmMin + 100f, TuningSetup.LaunchRpmMax);
            float value = profile.tuning.launchRpm;
            bool off = value <= 0f || value >= max;

            Text label = Label(content, 12, y, 150, 30, 13);
            label.text = labelText;
            Text valueText = Label(content, 340, y, 74, 30, 13, FontStyle.Normal, TextAnchor.MiddleRight);
            valueText.text = LaunchRpmText(off ? 0f : value);
            SliderAt(content, 160, y + 6, 175, TuningSetup.LaunchRpmMin, max, off ? max : value, v =>
            {
                // 右の端（上限の 50rpm 手前より右）は「使わない」
                float rpm = v >= max - 50f ? 0f : Mathf.Round(v / 100f) * 100f;
                valueText.text = LaunchRpmText(rpm);
                garage.SetTuning(nameof(TuningSetup.launchRpm), rpm);
            });
        }

        /// <summary>発進の回転の表示（0 は「使わない＝回転の上限まで回る」）。</summary>
        static string LaunchRpmText(float rpm) => rpm <= 0f ? "上限まで" : $"{rpm:0} rpm";

        float CurrentLsd(string field, float fallback)
        {
            var d = garage.CurrentSpec != null ? CarBuild.DrivenDiff(garage.CurrentSpec) : null;
            if (d == null) return fallback;
            switch (field)
            {
                case "lsdLockPower": return d.lockPower;
                case "lsdLockCoast": return d.lockCoast;
                case "lsdPreload": return d.preloadTorque;
                default: return fallback;
            }
        }

        static string FormatValue(float v, string unit)
        {
            if (unit == "N·m") return $"{v:0} N·m";
            if (unit == "m") return $"{v * 100f:+0;-0;0} cm";
            if (unit == "°") return $"{v:0.0}°";
            if (unit == "×") return $"×{v:0.00}";
            return $"{v:0.00}";
        }

        /// <summary>車種ごとの、パーツなしの性能（一覧の表示用。1回だけ計算して覚えておく）。</summary>
        static readonly Dictionary<string, string> carStats = new Dictionary<string, string>();

        static string CarStatsText(CarModel model)
        {
            if (!carStats.TryGetValue(model.id, out string text))
            {
                CarSpec spec = model.create();
                text = $"{spec.drivetrain.LayoutName}・{CarStats.PeakPower(spec, out _):0}PS・{spec.body.mass:0}kg";
                Object.Destroy(spec);
                carStats[model.id] = text;
            }
            return text;
        }

        void BuildCars()
        {
            PlayerProfile profile = garage.Profile;
            float y = 8f;
            Label(content, 12, y, 400, 26, 18, FontStyle.Bold).text = "クルマ（買う・乗り換える）";
            y += 32f;

            // 区分ごとに分けて見せる（車が 10 台になり、1 画面に入らなくなったので。2026-12-07）。
            // 最初は、いま乗っている車の区分
            if (carGrade == null) carGrade = CarCatalog.Find(profile.currentCar).grade;
            for (int i = 0; i < CarCatalog.Grades.Length; i++)
            {
                string grade = CarCatalog.Grades[i];
                Button b = ButtonAt(content, 12 + i * 96, y, 90, 30, grade, () => { carGrade = grade; Refresh(); });
                if (grade == carGrade) b.GetComponent<Image>().color = SelectedColor;
            }
            y += 38f;

            foreach (CarModel model in CarCatalog.Models)
            {
                if (model.grade != carGrade) continue;
                bool owned = GarageLogic.OwnsCar(profile, model.id);
                if (!owned && !GarageLogic.OnSale(profile, model)) continue; // まだ売っていない車（ストーリーをクリアしたら出る）は見せない
                RectTransform row = Row(content, y, 86);
                bool current = profile.currentCar == model.id;
                Label(row, 10, 4, 290, 22, 15, FontStyle.Bold).text = model.name;
                Label(row, 10, 26, 290, 20, 13).text = $"{CarStatsText(model)}   {(owned ? "持っている" : model.price == 0 ? "" : $"¥{model.price:N0}")}";
                Text desc = Label(row, 10, 48, 396, 36, 12);
                desc.horizontalOverflow = HorizontalWrapMode.Wrap;
                desc.text = model.description;
                desc.color = Grey;
                if (current)
                {
                    Text t = Label(row, 300, 8, 106, 34, 14, FontStyle.Bold, TextAnchor.MiddleCenter);
                    t.text = "乗っている";
                    t.color = Green;
                }
                else if (owned) ButtonAt(row, 300, 8, 106, 34, "乗る", () => garage.SwitchCar(model.id));
                else
                {
                    Button b = ButtonAt(row, 300, 8, 106, 34, "買う", () => garage.BuyCar(model.id));
                    if (profile.money < model.price) b.GetComponent<Image>().color = new Color(0.3f, 0.2f, 0.2f);
                }
                y += 92f;
            }
        }

        void BuildLooks()
        {
            PlayerProfile profile = garage.Profile;
            float y = 8f;
            Label(content, 12, y, 400, 26, 18, FontStyle.Bold).text = "見た目";
            y += 32f;
            Label(content, 12, y, 400, 22, 14, FontStyle.Bold).text = $"ボディの色（塗り替え ¥{CarLooks.PaintPrice:N0}）";
            y += 26f;
            for (int i = 0; i < CarLooks.Paints.Length; i++)
            {
                int index = i;
                float x = 12f + (i % 5) * 82f;
                float yy = y + (i / 5) * 44f;
                Swatch(x, yy, CarLooks.Paints[i].name, CarLooks.Paints[i].color, profile.paint == i, () => garage.Paint(index));
            }
            y += 96f;
            Label(content, 12, y, 400, 22, 14, FontStyle.Bold).text = $"ホイールの色（¥{CarLooks.RimPrice:N0}）";
            y += 26f;
            for (int i = 0; i < CarLooks.Rims.Length; i++)
            {
                int index = i;
                Swatch(12f + i * 82f, y, CarLooks.Rims[i].name, CarLooks.Rims[i].color, profile.rim == i, () => garage.PaintRims(index));
            }
            y += 56f;

            // GT ウイングの形: 3D モデルのある車（いまは Kaze 200T）で、エアロの「フルエアロ」を付けているときだけ選べる（見た目だけ）
            bool hasModel = CarFactory.HasModel(garage.BaseSpec);
            bool canChooseWing = hasModel && GarageLogic.WingLevel(profile) >= 2;
            if (canChooseWing)
            {
                Label(content, 12, y, 400, 22, 14, FontStyle.Bold).text = $"GTウイングの形（¥{CarLooks.WingPrice:N0}・見た目だけで走りは同じ）";
                y += 26f;
                for (int i = 0; i < CarLooks.WingStyles.Length; i++)
                {
                    int index = i;
                    bool selected = CarLooks.ClampWingStyle(profile.wingStyle) == i;
                    Button b = ButtonAt(content, 12f + (i % 3) * 136f, y + (i / 3) * 42f, 130, 36,
                                        (selected ? "● " : "") + CarLooks.WingStyles[i].name, () => garage.ChangeWing(index));
                    if (selected) b.GetComponent<Image>().color = SelectedColor;
                }
                y += 92f;
            }

            Text note = Label(content, 12, y, 400, 60, 12);
            note.horizontalOverflow = HorizontalWrapMode.Wrap;
            note.color = Grey;
            note.text = "リアウイングは、パーツの「エアロ」で変わります（なし=小さなリップ、Lv1=スポイラー、Lv2=GTウイング）。"
                        + (hasModel && !canChooseWing ? "このクルマは、フルエアロを付けると、前と横の下の板も付き、GTウイングの形を選べます。" : "")
                        + "色と形はクルマごとに覚えています。";
        }

        /// <summary>色の見本のボタン（いまの色には印を付ける）。</summary>
        void Swatch(float x, float y, string name, Color color, bool selected, UnityEngine.Events.UnityAction onClick)
        {
            Button b = ButtonAt(content, x, y, 76, 38, (selected ? "● " : "") + name, onClick);
            b.GetComponent<Image>().color = color;
            ColorBlock colors = b.colors;
            colors.highlightedColor = new Color(1.15f, 1.15f, 1.15f);
            colors.selectedColor = new Color(1.2f, 1.2f, 1.1f);
            b.colors = colors;
            Text t = b.GetComponentInChildren<Text>();
            t.fontSize = 12;
            float brightness = color.r * 0.3f + color.g * 0.59f + color.b * 0.11f;
            t.color = brightness > 0.55f ? Color.black : Color.white;
        }

        void BuildCourses()
        {
            PlayerProfile profile = garage.Profile;
            float y = 8f;
            Label(content, 12, y, 400, 26, 18, FontStyle.Bold).text = "コースへ出発";
            y += 34f;
            // 自由に走るコース（ゼロヨンの欄が入るように、1 行を低めにしている）
            foreach (var d in GarageController.Destinations)
            {
                RectTransform row = Row(content, y, 66);
                string scene = d.scene;
                ButtonAt(row, 10, 6, 400, 30, d.name, () => garage.Go(scene));
                Text record = Label(row, 14, 40, 400, 22, 11);
                record.color = Grey;
                record.text = string.IsNullOrEmpty(d.trackId) ? "自由に走れる広場（タイムや賞金はなし）" : RecordText(profile, d.trackId);
                y += 72f;
            }

            // 峠バトル: 相手の強さを選んで出発する
            RectTransform battleRow = Row(content, y, 118);
            Label(battleRow, 10, 4, 400, 22, 15, FontStyle.Bold).text = "峠バトル（AIと1対1・先行後追い）";
            Text rule = Label(battleRow, 10, 26, 400, 18, 12);
            rule.text = "2本走って先行と後追いを入れ替える。先行は1秒以上引き離せば勝ち";
            rule.color = Grey;
            for (int i = 0; i < Mocer.AI.AISkill.Levels.Length; i++)
            {
                int level = i;
                float x = 10f + i * 134f;
                ButtonAt(battleRow, x, 50, 128, 34, Mocer.AI.AISkill.Levels[i].name, () => garage.GoBattle(level));
                EventRecord rec = profile.FindRecord(Mocer.Race.BattleRules.RecordId(Mocer.Tracks.TrackLibrary.TougeId, i));
                Text wins = Label(battleRow, x, 88, 128, 20, 12, FontStyle.Normal, TextAnchor.MiddleCenter);
                wins.text = rec != null && rec.bestScore > 0 ? $"勝ち {rec.bestScore}回" : "まだ勝っていない";
                wins.color = rec != null && rec.bestScore > 0 ? Green : Grey;
            }
            y += 126f;

            // サーキットレース: クラスを選んで出発する
            RectTransform raceRow = Row(content, y, 118);
            Label(raceRow, 10, 4, 400, 22, 15, FontStyle.Bold).text = "サーキットレース（6台・3周）";
            Text raceRule = Label(raceRow, 10, 26, 400, 18, 12);
            raceRule.text = "最後尾からスタート。順位で賞金が出る（優勝がいちばん多い）";
            raceRule.color = Grey;
            for (int i = 0; i < Mocer.AI.AISkill.Levels.Length; i++)
            {
                int level = i;
                float x = 10f + i * 134f;
                ButtonAt(raceRow, x, 50, 128, 34, Mocer.AI.AISkill.Levels[i].name, () => garage.GoRace(level));
                EventRecord rec = profile.FindRecord(Mocer.Race.RaceRules.RecordId("circuit_wangan", i));
                Text best = Label(raceRow, x, 88, 128, 20, 12, FontStyle.Normal, TextAnchor.MiddleCenter);
                best.text = rec == null || rec.bestPosition <= 0 ? "まだ走っていない" : rec.bestScore > 0 ? $"優勝 {rec.bestScore}回" : $"最高 {rec.bestPosition}位";
                best.color = rec != null && rec.bestScore > 0 ? Green : Grey;
            }
            y += 126f;

            // ゼロヨン: 勝負の形と合図を切り替えて、相手の強さを選んで出発する
            RectTransform dragRow = Row(content, y, 118);
            Label(dragRow, 10, 4, 140, 22, 15, FontStyle.Bold).text = "ゼロヨン（400m）";
            Mocer.Race.DragFormat format = profile.dragFormat == 1 ? Mocer.Race.DragFormat.BestOfThree : Mocer.Race.DragFormat.Single;
            ButtonAt(dragRow, 150, 2, 126, 22, format == Mocer.Race.DragFormat.Single ? "勝負: 1本勝負" : "勝負: 3本勝負", garage.ToggleDragFormat);
            ButtonAt(dragRow, 282, 2, 126, 22, profile.dragSignal == 1 ? "合図: 振り下ろし" : "合図: 信号の柱", garage.ToggleDragSignal);
            Text dragRule = Label(dragRow, 10, 28, 300, 18, 12);
            dragRule.text = "先にゴールで勝ち。フライング・はみ出しは負け";
            dragRule.color = Grey;
            // 変速: ゼロヨンはふだん MT（自分でシフト）。AT にもできる（走っている間も M で切り替えられる）
            ButtonAt(dragRow, 314, 27, 94, 20, profile.dragShift == 1 ? "変速: AT" : "変速: MT", garage.ToggleDragShift);
            for (int i = 0; i < Mocer.AI.DragSkill.Levels.Length; i++)
            {
                int level = i;
                float x = 10f + i * 134f;
                ButtonAt(dragRow, x, 50, 128, 34, Mocer.AI.DragSkill.Levels[i].name, () => garage.GoDrag(level));
                EventRecord rec = profile.FindRecord(Mocer.Race.DragRules.RecordId(Mocer.Tracks.TrackLibrary.DragId, format, i));
                Text wins = Label(dragRow, x, 88, 128, 20, 12, FontStyle.Normal, TextAnchor.MiddleCenter);
                wins.text = rec != null && rec.bestScore > 0 ? $"勝ち {rec.bestScore}回" : "まだ勝っていない";
                wins.color = rec != null && rec.bestScore > 0 ? Green : Grey;
            }
        }

        static string RecordText(PlayerProfile profile, string trackId)
        {
            EventRecord ta = profile.FindRecord(trackId + "_ta");
            EventRecord drift = profile.FindRecord(trackId + "_drift");
            string taText = ta != null && ta.bestTime >= 0f ? $"{Mocer.Race.LapTimer.Format(ta.bestTime)}（{ta.bestRank}）" : "記録なし";
            string driftText = drift != null && drift.bestScore >= 0 ? $"{drift.bestScore:N0}点（{drift.bestRank}）" : "記録なし";
            return $"タイムアタック {taText}   ドリフト {driftText}";
        }

        // ---- 画面の組み立て -----------------------------------------------------------

        void Build()
        {
            font = Font.CreateDynamicFontFromOSFont(new[] { "Hiragino Sans", "Hiragino Kaku Gothic ProN", "Yu Gothic UI", "Meiryo", "Arial" }, 16);
            var canvasObject = new GameObject("GarageCanvas");
            canvasObject.transform.SetParent(transform, false);
            canvasObject.layer = 5;
            canvas = canvasObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280f, 720f);
            scaler.matchWidthOrHeight = 0.5f;
            canvasObject.AddComponent<GraphicRaycaster>(); // マウスでクリックできるようにする

            RectTransform root = (RectTransform)canvasObject.transform;
            RectTransform headerPanel = Panel(root, new Vector2(0f, 1f), new Vector2(12f, -12f), new Vector2(628f, 44f));
            header = Label(headerPanel, 14, 6, 600, 32, 20, FontStyle.Bold);

            RectTransform tabs = Panel(root, new Vector2(0f, 1f), new Vector2(12f, -64f), new Vector2(190f, 556f));
            float y = 10f;
            tabButtons.Add((ButtonAt(tabs, 10, y, 170, 32, "クルマ", ShowCars), Tab.Cars, default));
            y += 40f;
            Label(tabs, 12, y, 170, 20, 12).text = "パーツ";
            y += 22f;
            foreach (PartCategory c in System.Enum.GetValues(typeof(PartCategory)))
            {
                PartCategory captured = c;
                Button b = ButtonAt(tabs, 10, y, 170, 32, PartCatalog.CategoryName(c), () => ShowParts(captured));
                tabButtons.Add((b, Tab.Parts, c));
                y += 36f;
            }
            y += 8f;
            tabButtons.Add((ButtonAt(tabs, 10, y, 170, 32, "タイヤ", ShowTires), Tab.Tires, default));
            y += 36f;
            tabButtons.Add((ButtonAt(tabs, 10, y, 170, 32, "セッティング", ShowTuning), Tab.Tuning, default));
            y += 36f;
            tabButtons.Add((ButtonAt(tabs, 10, y, 170, 32, "見た目", ShowLooks), Tab.Looks, default));
            y += 36f;
            tabButtons.Add((ButtonAt(tabs, 10, y, 170, 32, "コースへ", ShowCourses), Tab.Courses, default));
            y += 40f;
            Button toTitle = ButtonAt(tabs, 10, y, 170, 30, "タイトルへ", () => garage.Go("Title"));
            toTitle.GetComponent<Image>().color = new Color(0.16f, 0.17f, 0.2f, 1f);

            contentPanel = Panel(root, new Vector2(0f, 1f), new Vector2(210f, -64f), new Vector2(430f, 640f));
            content = NewPage();

            RectTransform statsPanel = Panel(root, new Vector2(1f, 0f), new Vector2(-12f, 12f), new Vector2(330f, 200f));
            stats = Label(statsPanel, 14, 8, 306, 186, 14);
            stats.alignment = TextAnchor.UpperLeft;
            stats.supportRichText = true;
            stats.lineSpacing = 1.1f;

            RectTransform toastRect = Panel(root, new Vector2(1f, 1f), new Vector2(-12f, -12f), new Vector2(420f, 60f));
            toastPanel = toastRect.gameObject;
            toast = Label(toastRect, 12, 6, 396, 50, 13, FontStyle.Normal, TextAnchor.MiddleLeft);
            toast.horizontalOverflow = HorizontalWrapMode.Wrap;
            toastPanel.SetActive(false);
        }

        RectTransform Panel(RectTransform parent, Vector2 corner, Vector2 offset, Vector2 size)
        {
            var go = new GameObject("Panel", typeof(RectTransform));
            go.layer = 5;
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = rt.pivot = corner;
            rt.anchoredPosition = offset;
            rt.sizeDelta = size;
            go.AddComponent<Image>().color = PanelColor;
            return rt;
        }

        /// <summary>中身の欄の1行ぶんの下地。</summary>
        RectTransform Row(RectTransform parent, float y, float height)
        {
            RectTransform rt = Place(new GameObject("Row", typeof(RectTransform)), parent, 8f, y, 414f, height);
            rt.gameObject.AddComponent<Image>().color = new Color(1f, 1f, 1f, 0.06f);
            return rt;
        }

        static RectTransform Place(GameObject go, RectTransform parent, float x, float y, float width, float height)
        {
            go.layer = 5;
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, -y);
            rt.sizeDelta = new Vector2(width, height);
            return rt;
        }

        Text Label(RectTransform parent, float x, float y, float width, float height, int size,
                   FontStyle style = FontStyle.Normal, TextAnchor anchor = TextAnchor.MiddleLeft)
        {
            RectTransform rt = Place(new GameObject("Label", typeof(RectTransform)), parent, x, y, width, height);
            var text = rt.gameObject.AddComponent<Text>();
            text.font = font;
            text.fontSize = size;
            text.fontStyle = style;
            text.alignment = anchor;
            text.color = Color.white;
            text.raycastTarget = false;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            return text;
        }

        Button ButtonAt(RectTransform parent, float x, float y, float width, float height, string label, UnityEngine.Events.UnityAction onClick)
        {
            RectTransform rt = Place(new GameObject("Button", typeof(RectTransform)), parent, x, y, width, height);
            var image = rt.gameObject.AddComponent<Image>();
            image.color = ButtonColor;
            var button = rt.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            ColorBlock colors = button.colors;
            colors.highlightedColor = new Color(1.3f, 1.3f, 1.3f);
            colors.selectedColor = new Color(1.4f, 1.4f, 1.2f);
            button.colors = colors;
            button.onClick.AddListener(onClick);
            Text text = Label(rt, 0, 0, width, height, 14, FontStyle.Bold, TextAnchor.MiddleCenter);
            text.text = label;
            return button;
        }

        Slider SliderAt(RectTransform parent, float x, float y, float width, float min, float max, float value, UnityEngine.Events.UnityAction<float> onChange)
        {
            RectTransform rt = Place(new GameObject("Slider", typeof(RectTransform)), parent, x, y, width, 18f);
            var slider = rt.gameObject.AddComponent<Slider>();

            RectTransform background = Place(new GameObject("Background", typeof(RectTransform)), rt, 0, 6, width, 6);
            background.gameObject.AddComponent<Image>().color = new Color(1f, 1f, 1f, 0.2f);

            RectTransform fillArea = Place(new GameObject("Fill Area", typeof(RectTransform)), rt, 0, 6, width, 6);
            // 塗りとつまみは、スライダーが自分で位置と幅を決める（ここでは形だけ用意する）
            RectTransform fill = Place(new GameObject("Fill", typeof(RectTransform)), fillArea, 0, 0, 0, 6);
            fill.anchorMin = new Vector2(0f, 0f);
            fill.anchorMax = new Vector2(0f, 1f);
            fill.pivot = new Vector2(0.5f, 0.5f);
            fill.anchoredPosition = Vector2.zero;
            fill.sizeDelta = Vector2.zero;
            fill.gameObject.AddComponent<Image>().color = SelectedColor;

            RectTransform handleArea = Place(new GameObject("Handle Area", typeof(RectTransform)), rt, 0, 0, width, 18);
            RectTransform handle = Place(new GameObject("Handle", typeof(RectTransform)), handleArea, 0, 0, 14, 18);
            handle.pivot = new Vector2(0.5f, 0.5f);
            handle.anchoredPosition = Vector2.zero;
            handle.sizeDelta = new Vector2(14f, 0f);
            Image handleImage = handle.gameObject.AddComponent<Image>();
            handleImage.color = Color.white;

            slider.fillRect = fill;
            slider.handleRect = handle;
            slider.targetGraphic = handleImage;
            slider.direction = Slider.Direction.LeftToRight;
            slider.minValue = min;
            slider.maxValue = max;
            slider.SetValueWithoutNotify(value);
            slider.onValueChanged.AddListener(onChange);
            return slider;
        }
    }
}
