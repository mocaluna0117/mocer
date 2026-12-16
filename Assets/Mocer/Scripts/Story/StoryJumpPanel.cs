using System.Collections.Generic;
using Mocer.Hud;
using Mocer.Vehicle;
using UnityEngine;
using UnityEngine.UI;

namespace Mocer.Story
{
    /// <summary>
    /// 開発用: ストーリーを途中から始める画面（タイトルの「開発: 途中から」。エディタと開発用のアプリだけに出す）。
    /// 2026-12-09、ユーザー: 「開発中として、ストーリーを途中からやれる機能が欲しいです」。
    ///   上: 章（序章 / 1 章 / 2 章）・車（最初の 6 台から。押すたびに替わる）・閉じる
    ///   下: その章の出来事の一覧。押すと、そこから始める（StoryLogic.StartAt でセーブを作り、StoryDirector を始める）
    /// </summary>
    public class StoryJumpPanel : MonoBehaviour
    {
        /// <summary>この画面を出してよいか（エディタか、開発用のアプリのときだけ。売るアプリには出さない）。</summary>
        public static bool Available => Application.isEditor || Debug.isDebugBuild;

        /// <summary>閉じたときに呼ぶ（タイトルのメニューに戻る）。</summary>
        public System.Action Closed;

        RectTransform panel, list;
        Button chapterButton0, chapterButton1, chapterButton2, chapterButton3, carButton, closeButton;
        readonly List<Button> stepButtons = new List<Button>();
        readonly List<CarModel> cars = new List<CarModel>();
        int chapter = 1, carIndex;

        /// <summary>いま選んでいる章（テスト用）。</summary>
        public int Chapter => chapter;

        /// <summary>いま選んでいる車（テスト用）。</summary>
        public CarModel Car => cars.Count > 0 ? cars[carIndex] : null;

        /// <summary>表示しているか。</summary>
        public bool Visible => panel != null && panel.gameObject.activeSelf;

        public static StoryJumpPanel Create(RectTransform parent)
        {
            var go = new GameObject("StoryJumpPanel");
            go.transform.SetParent(parent, false);
            var view = go.AddComponent<StoryJumpPanel>();
            view.Build(parent);
            return view;
        }

        void Build(RectTransform parent)
        {
            cars.AddRange(StoryLogic.StarterCars());
            panel = MenuKit.CenterPanel(parent, 880f, 690f);
            panel.GetComponent<Image>().color = new Color(0.03f, 0.035f, 0.05f, 0.97f);
            Text head = MenuKit.Label(panel, 30, 10, 820, 30, 18, FontStyle.Bold);
            head.text = "開発: ストーリーを途中から（押した出来事から始める。いまのセーブは上書き）";
            head.color = StoryStyle.Accent;

            chapterButton0 = MenuKit.Button(panel, 30, 48, 90, 34, "序章", () => SetChapter(0), 15);
            chapterButton1 = MenuKit.Button(panel, 128, 48, 90, 34, "1 章", () => SetChapter(1), 15);
            chapterButton2 = MenuKit.Button(panel, 226, 48, 90, 34, "2 章", () => SetChapter(2), 15);
            chapterButton3 = MenuKit.Button(panel, 324, 48, 90, 34, "3 章", () => SetChapter(3), 15);
            carButton = MenuKit.Button(panel, 424, 48, 266, 34, "", NextCar, 14);
            closeButton = MenuKit.Button(panel, 700, 48, 150, 34, "閉じる（Esc）", Close, 15);

            list = MenuKit.Place(new GameObject("Steps", typeof(RectTransform)), panel, 30, 94, 820, 580);
            RefreshCar();
            SetChapter(chapter);
            panel.gameObject.SetActive(false);
        }

        /// <summary>画面を出す。</summary>
        public void Show()
        {
            panel.gameObject.SetActive(true);
            MenuKit.Select(stepButtons.Count > 0 ? stepButtons[0] : closeButton);
        }

        public void Close()
        {
            panel.gameObject.SetActive(false);
            Closed?.Invoke();
        }

        /// <summary>章を替えて、出来事の一覧を作り直す。</summary>
        public void SetChapter(int c)
        {
            chapter = Mathf.Clamp(c, 0, StoryChapters.LastChapter);
            foreach (Button b in stepButtons) Destroy(b.gameObject);
            stepButtons.Clear();
            StoryStep[] steps = StoryChapters.Steps(chapter);
            for (int i = 0; i < steps.Length; i++)
            {
                int index = i;
                Button b = MenuKit.Button(list, 0, i * 31, 820, 28, $"   {i + 1,2}.  {steps[i].Label}", () => StartFrom(index), 14);
                b.GetComponentInChildren<Text>().alignment = TextAnchor.MiddleLeft;
                stepButtons.Add(b);
            }
            MenuKit.SetLabel(chapterButton0, chapter == 0 ? "▶ 序章" : "序章");
            MenuKit.SetLabel(chapterButton1, chapter == 1 ? "▶ 1 章" : "1 章");
            MenuKit.SetLabel(chapterButton2, chapter == 2 ? "▶ 2 章" : "2 章");
            MenuKit.SetLabel(chapterButton3, chapter == 3 ? "▶ 3 章" : "3 章");
            var all = new List<Selectable> { chapterButton0, chapterButton1, chapterButton2, chapterButton3, carButton };
            all.AddRange(stepButtons);
            all.Add(closeButton);
            MenuKit.LinkVertical(all.ToArray());
        }

        /// <summary>車を次の 1 台に替える（車選びより後から始めるときに、その車を持っていることにする）。</summary>
        public void NextCar()
        {
            if (cars.Count == 0) return;
            carIndex = (carIndex + 1) % cars.Count;
            RefreshCar();
        }

        void RefreshCar()
        {
            // 押すと次の車に替わる（3 章のボタンを足して幅が狭くなったので、短く）
            MenuKit.SetLabel(carButton, cars.Count > 0 ? $"車: {cars[carIndex].name}  ▶" : "車: なし");
        }

        /// <summary>その出来事から始める。</summary>
        public void StartFrom(int step)
        {
            StoryLogic.StartAt(chapter, step, Car?.id);
            panel.gameObject.SetActive(false);
            StoryDirector.Begin();
        }
    }
}
