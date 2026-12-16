using System.IO;
using Mocer.Garage;
using Mocer.Save;
using Mocer.Story;
using Mocer.Vehicle;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Mocer.Hud
{
    /// <summary>
    /// タイトル画面。いま乗っている車を回転台に飾り、メニューを出す。
    ///   ストーリー（はじめから / つづきから） / フリー走行（ガレージへ） / 設定 / クレジット / 終了
    /// ストーリーとフリー走行は 1 つのセーブを使う。ストーリーをはじめから始めると、セーブを新しくする
    /// （前のセーブは別のファイルに残す。ユーザーが選んだ、2026-12-07）。
    /// フリー走行は、自分の車を持っているときだけ（ストーリーの序章で車を選ぶまでは借りた車なので、できない）。
    /// </summary>
    public class TitleMenu : MonoBehaviour
    {
        [Tooltip("飾る車（展示用。物理では動かさない）")]
        public VehicleController car;
        [Tooltip("車を載せて回す台")]
        public Transform turntable;
        public float spinSpeed = 12f;

        Canvas canvas;
        RectTransform root, menu, confirm;
        SettingsPanel settings;
        CreditsPanel credits;
        Button storyButton, startButton, settingsButton, creditsButton, quitButton, confirmYes, confirmNo, devButton;
        StoryJumpPanel jump;

        /// <summary>開発用の「途中から」の画面（エディタと開発用のアプリだけ。無ければ null）。</summary>
        public StoryJumpPanel Jump => jump;

        public Canvas Canvas => canvas;
        public SettingsPanel Settings => settings;
        /// <summary>クレジットの画面（ほかの人の素材とライセンス）。</summary>
        public CreditsPanel Credits => credits;

        void Start()
        {
            MenuKit.EnsureEventSystem();
            MenuKit.ApplyVolume();
            ShowPlayerCar();
            Build();
            MenuKit.Select(storyButton);
        }

        void ShowPlayerCar()
        {
            if (car == null) return;
            PlayerProfile profile = GameProfile.Current;
            car.externalStepping = true;
            car.spec = GarageLogic.BuildSpec(CarCatalog.Create(profile.currentCar), profile);
            car.Setup();
            if (car.Body != null) car.Body.isKinematic = true;
            if (CarFactory.HasVisuals(car)) CarFactory.RebuildBody(car, GarageLogic.Look(profile));
        }

        void Build()
        {
            root = MenuKit.CreateCanvas(transform, "TitleCanvas", 50, out canvas);

            // タイトル（左上）
            RectTransform titleBox = MenuKit.Place(new GameObject("Title", typeof(RectTransform)), root, 60, 70, 700, 160);
            Text title = MenuKit.Label(titleBox, 0, 0, 700, 90, 72, FontStyle.Bold);
            title.text = "MOCER";
            GameFonts.ApplyHeading(title); // 見出しの字（Dela Gothic One）
            title.color = Color.white;
            var shadow = title.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.6f);
            shadow.effectDistance = new Vector2(3f, -3f);
            Text sub = MenuKit.Label(titleBox, 6, 92, 700, 30, 20, FontStyle.Bold);
            sub.text = "峠ドリフト ・ 峠バトル ・ サーキットレース";
            sub.color = new Color(1f, 0.55f, 0.45f);

            // メニュー（左下）
            PlayerProfile profile = GameProfile.Current;
            StoryState story = profile.story;
            // 5 つのボタンが入るよう、前（y 250・ボタンの高さ 48）より上から始めて、間を詰めた（2026-12-16）
            menu = MenuKit.Place(new GameObject("Menu", typeof(RectTransform)), root, 60, 236, 340, 434);
            menu.gameObject.AddComponent<Image>().color = MenuKit.PanelColor;
            string storyLabel = !story.started ? "ストーリー（はじめから）"
                : StoryChapters.Finished(story) ? "ストーリー（はじめからもう一度）"
                : "ストーリー（つづきから）";
            storyButton = MenuKit.Button(menu, 30, 22, 280, 56, storyLabel, OnStory, 20);
            startButton = MenuKit.Button(menu, 30, 88, 280, 44, "フリー走行", StartGame, 18);
            settingsButton = MenuKit.Button(menu, 30, 140, 280, 44, "設定", OpenSettings, 18);
            creditsButton = MenuKit.Button(menu, 30, 192, 280, 44, "クレジット", OpenCredits, 18);
            quitButton = MenuKit.Button(menu, 30, 244, 280, 44, "終了", Quit, 18);
            startButton.interactable = StoryLogic.CanFreePlay(profile);
            // 押せないボタンには、キーボードの ↑↓ で止まらないようにする
            if (startButton.interactable) MenuKit.LinkVertical(storyButton, startButton, settingsButton, creditsButton, quitButton);
            else MenuKit.LinkVertical(storyButton, settingsButton, creditsButton, quitButton);

            Text info = MenuKit.Label(menu, 30, 298, 280, 80, 14);
            info.alignment = TextAnchor.UpperLeft;
            string carLine = profile.HasCar
                ? $"いまの車  {CarCatalog.Find(profile.currentCar).name}"
                : $"借りている車  {CarCatalog.Find(CarCatalog.StarterId).name}（鷲尾の車）";
            string debtLine = story.debt > 0 ? $"\n鷲尾への借り ¥{story.debt:N0}" : "";
            string freeLine = profile.HasCar ? "" : "\nフリー走行は、序章で車を選ぶとできる";
            info.text = $"所持金 ¥{profile.money:N0}\n{carLine}{debtLine}{freeLine}";
            info.color = MenuKit.Grey;
            Text hint = MenuKit.Label(menu, 30, 386, 280, 36, 12);
            hint.text = "↑↓ / 十字キーで選んで、Enter / A で決定";
            hint.color = MenuKit.Grey;

            BuildConfirm();

            // 開発用: ストーリーを途中から（エディタと開発用のアプリだけ。2026-12-09）
            if (StoryJumpPanel.Available)
            {
                devButton = MenuKit.Button(root, 60, 678, 340, 30, "開発: ストーリーを途中から", OpenJump, 14);
                jump = StoryJumpPanel.Create(root);
                jump.Closed = () => { menu.gameObject.SetActive(true); devButton.gameObject.SetActive(true); MenuKit.Select(devButton); };
                // キーボードの ↑↓ でも選べるよう、メニューのいちばん下につなぐ
                if (startButton.interactable) MenuKit.LinkVertical(storyButton, startButton, settingsButton, creditsButton, quitButton, devButton);
                else MenuKit.LinkVertical(storyButton, settingsButton, creditsButton, quitButton, devButton);
            }

            settings = SettingsPanel.Create(root);
            settings.Closed = () => { menu.gameObject.SetActive(true); MenuKit.Select(settingsButton); };
            credits = CreditsPanel.Create(root);
            credits.Closed = () =>
            {
                menu.gameObject.SetActive(true);
                if (devButton != null) devButton.gameObject.SetActive(true); // 開くときに隠した開発用のボタン（枠と重なるため）を戻す
                MenuKit.Select(creditsButton);
            };
        }

        /// <summary>ストーリーをはじめから始めるときの、確かめの枠（いまのセーブを別のファイルに残すことを伝える）。</summary>
        void BuildConfirm()
        {
            confirm = MenuKit.CenterPanel(root, 600f, 300f);
            confirm.GetComponent<Image>().color = new Color(0.03f, 0.035f, 0.05f, 0.97f);
            Text head = MenuKit.Label(confirm, 0, 18, 600, 36, 22, FontStyle.Bold, TextAnchor.MiddleCenter);
            head.text = "ストーリーをはじめから始める";
            Text body = MenuKit.Label(confirm, 40, 62, 520, 150, 16, FontStyle.Normal, TextAnchor.UpperLeft);
            body.lineSpacing = 1.2f;
            string backup = File.Exists(GameProfile.CurrentPath)
                ? $"いまのセーブ（お金・車・記録）は、同じフォルダの「{Path.GetFileName(StoryLogic.BackupPath(GameProfile.CurrentPath))}」に残します。\n"
                : "";
            body.text = "お金と車は最初からになります。序章は、鷲尾に借りた車で走ります。\n" + backup +
                        "キー配置・ドリフト補助・走行ライン・音量の設定は、そのまま引き継ぎます。";
            confirmYes = MenuKit.Button(confirm, 60, 226, 230, 50, "はじめる", BeginNewStory, 18);
            confirmNo = MenuKit.Button(confirm, 310, 226, 230, 50, "やめる", CloseConfirm, 18);
            confirmYes.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnRight = confirmNo };
            confirmNo.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnLeft = confirmYes };
            confirm.gameObject.SetActive(false);
        }

        /// <summary>確かめの枠を開いているか（テスト用）。</summary>
        public bool ConfirmVisible => confirm != null && confirm.gameObject.activeSelf;

        /// <summary>「ストーリー」: つづきがあればそこから。無ければ（または終えていれば）、はじめから始めるかを確かめる。</summary>
        public void OnStory()
        {
            StoryState story = GameProfile.Current.story;
            if (story.started && !StoryChapters.Finished(story))
            {
                StoryDirector.Begin();
                return;
            }
            menu.gameObject.SetActive(false);
            confirm.gameObject.SetActive(true);
            MenuKit.Select(confirmYes);
        }

        void CloseConfirm()
        {
            confirm.gameObject.SetActive(false);
            menu.gameObject.SetActive(true);
            MenuKit.Select(storyButton);
        }

        /// <summary>開発用の「途中から」の画面を開く。</summary>
        public void OpenJump()
        {
            if (jump == null) return;
            menu.gameObject.SetActive(false);
            devButton.gameObject.SetActive(false);
            jump.Show();
        }

        /// <summary>ストーリーをはじめから始める（いまのセーブを別のファイルに残して、新しいセーブにする）。</summary>
        public void BeginNewStory()
        {
            confirm.gameObject.SetActive(false);
            StoryLogic.StartNewStory();
            StoryDirector.Begin();
        }

        void Update()
        {
            if (turntable != null) turntable.Rotate(0f, spinSpeed * Time.deltaTime, 0f, Space.World);
            Keyboard keys = Keyboard.current;
            Gamepad pad = Gamepad.current;
            bool back = (keys != null && keys.escapeKey.wasPressedThisFrame) || (pad != null && pad.buttonEast.wasPressedThisFrame);
            if (ConfirmVisible && back) CloseConfirm();
            if (jump != null && jump.Visible && back) jump.Close();
            if (credits != null && credits.Visible)
            {
                // クレジット: ↑↓で読み進め、Esc / B で閉じる
                if (back) credits.Close();
                else credits.Tick(Time.unscaledDeltaTime);
            }
            if (settings == null || !settings.Visible) return;
            if (back) settings.Close();
        }

        /// <summary>「フリー走行」: ガレージへ（自分の車を持っているときだけ）。</summary>
        public void StartGame()
        {
            if (!StoryLogic.CanFreePlay(GameProfile.Current)) return;
            if (!Application.CanStreamedLevelBeLoaded("Garage"))
            {
                GameMessages.Post("ガレージのシーンがありません（メニューの「すべてのシーンを作成」で作れます）", new Color(1f, 0.5f, 0.4f));
                return;
            }
            SceneManager.LoadScene("Garage");
        }

        void OpenSettings()
        {
            menu.gameObject.SetActive(false);
            settings.Show();
        }

        /// <summary>「クレジット」: ほかの人の素材とライセンスの画面を開く。</summary>
        public void OpenCredits()
        {
            menu.gameObject.SetActive(false);
            if (devButton != null) devButton.gameObject.SetActive(false);
            credits.Show();
        }

        void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
