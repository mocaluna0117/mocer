using System.Collections.Generic;
using Mocer.Garage;
using Mocer.Hud;
using Mocer.Vehicle;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Mocer.Story
{
    /// <summary>
    /// 序章の終わりの車選び。工場の中古車（区分「はじめ」の 6 台）から 1 台を選ぶ。お金は鷲尾に借りる。
    /// 左に車の一覧、右に選んでいる車の 3D、下に鷲尾のひとこと（台詞のファイルの「車選び_&lt;車の識別名&gt;」）。
    /// 「この車にする」→ 確かめの枠 →「決める」で Chosen が入る（StoryDirector がセーブに書く）。
    /// </summary>
    public class CarChoiceView : MonoBehaviour
    {
        /// <summary>選んで決めた車の識別名（決めるまでは null）。</summary>
        public string Chosen { get; private set; }

        /// <summary>いま一覧で選んでいる車（テスト用）。</summary>
        public CarModel Selected => models.Count > 0 ? models[selected] : null;

        StoryScript script;
        readonly List<CarModel> models = new List<CarModel>();
        readonly List<Button> buttons = new List<Button>();
        int selected;
        Text nameText, specText, commentText, confirmText;
        RectTransform confirm;
        Button decideButton, confirmYes, confirmNo;
        VehicleController preview;
        GameObject floor;
        float spin;

        public static CarChoiceView Show(StoryScript script)
        {
            var go = new GameObject("CarChoiceView");
            var view = go.AddComponent<CarChoiceView>();
            view.script = script ?? new StoryScript();
            view.Build();
            return view;
        }

        void Build()
        {
            models.AddRange(StoryLogic.StarterCars());
            MenuKit.EnsureEventSystem();
            RectTransform root = MenuKit.CreateCanvas(transform, "CarChoiceCanvas", 200, out _);

            // 場所の名前（左上）
            RectTransform bar = MenuKit.Place(new GameObject("PlaceBar", typeof(RectTransform)), root, 48, 44, 4, 26);
            bar.gameObject.AddComponent<Image>().color = StoryStyle.Accent;
            Text place = MenuKit.Label(root, 62, 40, 700, 34, 20, FontStyle.Bold);
            place.text = "鷲尾の工場 ・ 奥の中古車";
            place.color = StoryStyle.TextColor;

            // 車の一覧（左）
            RectTransform list = MenuKit.Place(new GameObject("List", typeof(RectTransform)), root, 48, 92, 400, 424);
            list.gameObject.AddComponent<Image>().color = StoryStyle.PanelColor;
            Text head = MenuKit.Label(list, 20, 10, 360, 28, 15, FontStyle.Bold);
            head.text = "1 台を選ぶ（お金は鷲尾に借りる）";
            head.color = StoryStyle.SubColor;
            for (int i = 0; i < models.Count; i++)
            {
                int index = i;
                CarModel m = models[i];
                Button b = MenuKit.Button(list, 20, 44 + i * 52, 360, 44, $"{m.name}    ¥{m.price:N0}", () => OnPick(index), 17);
                buttons.Add(b);
            }
            decideButton = MenuKit.Button(list, 20, 44 + models.Count * 52 + 8, 360, 44, "この車にする", OpenConfirm, 18);
            var all = new List<Selectable>(buttons) { decideButton };
            MenuKit.LinkVertical(all.ToArray());

            // 選んでいる車の名前と性能（右上）
            nameText = MenuKit.Label(root, 500, 92, 740, 44, 30, FontStyle.Bold);
            nameText.color = StoryStyle.TextColor;
            specText = MenuKit.Label(root, 502, 136, 740, 50, 16);
            specText.color = StoryStyle.SubColor;
            specText.alignment = TextAnchor.UpperLeft;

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
            hint.text = "↑↓ / マウスで選ぶ    Enter / クリックで決める";
            hint.color = StoryStyle.SubColor;

            // 確かめの枠（「この車にする」を押したとき）
            confirm = MenuKit.CenterPanel(root, 520f, 220f);
            confirm.GetComponent<Image>().color = new Color(0.03f, 0.035f, 0.05f, 0.97f);
            confirmText = MenuKit.Label(confirm, 30, 24, 460, 100, 19, FontStyle.Normal, TextAnchor.MiddleCenter);
            confirmText.color = StoryStyle.TextColor;
            confirmYes = MenuKit.Button(confirm, 40, 146, 210, 48, "決める", Decide, 18);
            confirmNo = MenuKit.Button(confirm, 270, 146, 210, 48, "やめる", CloseConfirm, 18);
            confirmYes.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnRight = confirmNo };
            confirmNo.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnLeft = confirmYes };
            confirm.gameObject.SetActive(false);

            if (models.Count > 0) OnPick(0);
            MenuKit.Select(buttons.Count > 0 ? buttons[0] : decideButton);
        }

        /// <summary>一覧で車を選ぶ（名前・性能・鷲尾のひとこと・3D を替える）。</summary>
        void OnPick(int index)
        {
            if (index < 0 || index >= models.Count) return;
            selected = index;
            CarModel m = models[index];
            nameText.text = m.name;
            specText.text = $"¥{m.price:N0}（借りる）\n{m.description}";
            StorySection s = script.Get("車選び_" + m.id);
            commentText.text = s != null && s.lines.Count > 0 ? s.lines[0].text : m.description;
            for (int i = 0; i < buttons.Count; i++)
                buttons[i].GetComponent<Image>().color = i == index ? new Color(1f, 0.78f, 0.6f) : Color.white;
            ShowPreview(m);
        }

        void ShowPreview(CarModel m)
        {
            if (preview != null) Destroy(preview.gameObject);
            CarSpec spec = m.create();
            var look = new CarLook { paint = CarLooks.Paint(m.defaultPaint), rim = CarLooks.Rim(0) };
            preview = CarFactory.Create(spec, true, null, look);
            preview.gameObject.name = "PreviewCar";
            preview.externalStepping = true; // 飾るだけ（物理では動かさない）
            if (preview.Body != null) preview.Body.isKinematic = true;
            // カメラ（StoryDirector の舞台: 0, 1.25, -6.2）から見て、画面の右寄りに置く
            preview.transform.SetPositionAndRotation(new Vector3(1.9f, 0f, 1.8f), Quaternion.Euler(0f, spin, 0f));
            if (floor == null)
            {
                // 車を載せる暗い丸い台（宙に浮いて見えないように）
                floor = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                floor.name = "PreviewFloor";
                Destroy(floor.GetComponent<Collider>());
                floor.transform.SetPositionAndRotation(new Vector3(1.9f, -0.02f, 1.8f), Quaternion.identity);
                floor.transform.localScale = new Vector3(6.4f, 0.01f, 6.4f);
                floor.GetComponent<MeshRenderer>().sharedMaterial = CarFactory.MakeMaterial(new Color(0.09f, 0.08f, 0.075f), 0.35f);
            }
        }

        void OpenConfirm()
        {
            if (Selected == null) return;
            CarModel m = Selected;
            confirmText.text = $"{m.name} にする。\n¥{m.price:N0} を鷲尾に借りる。\n（あとで変えることはできない）";
            confirm.gameObject.SetActive(true);
            MenuKit.Select(confirmYes);
        }

        void CloseConfirm()
        {
            confirm.gameObject.SetActive(false);
            MenuKit.Select(decideButton);
        }

        void Decide()
        {
            if (Selected != null) Chosen = Selected.id;
        }

        /// <summary>車を選んで決める（テスト用）。</summary>
        public void Choose(string carId)
        {
            int i = models.FindIndex(m => m.id == carId);
            if (i < 0) return;
            OnPick(i);
            Decide();
        }

        void Update()
        {
            spin += 14f * Time.unscaledDeltaTime;
            if (preview != null) preview.transform.rotation = Quaternion.Euler(0f, 150f + spin, 0f);

            // 一覧のボタンに選択が移ったら、その車を見せる（キーボードの ↑↓ で選んだとき）
            var es = UnityEngine.EventSystems.EventSystem.current;
            if (es != null && es.currentSelectedGameObject != null && !confirm.gameObject.activeSelf)
            {
                int i = buttons.FindIndex(b => b.gameObject == es.currentSelectedGameObject);
                if (i >= 0 && i != selected) OnPick(i);
            }

            // 確かめの枠は Esc で閉じる
            Keyboard keys = Keyboard.current;
            Gamepad pad = Gamepad.current;
            if (confirm.gameObject.activeSelf && ((keys != null && keys.escapeKey.wasPressedThisFrame) || (pad != null && pad.buttonEast.wasPressedThisFrame)))
                CloseConfirm();
        }

        void OnDestroy()
        {
            if (preview != null) Destroy(preview.gameObject);
            if (floor != null) Destroy(floor);
        }
    }
}
