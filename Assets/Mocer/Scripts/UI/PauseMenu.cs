using Mocer.Core;
using Mocer.Race;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Mocer.Hud
{
    /// <summary>
    /// 一時停止メニュー。Esc（ゲームパッドは Start）で開く/閉じる。
    /// 開いている間はゲームの時間と音を止める。
    ///   続ける / やり直す / 設定 / ガレージへ / タイトルへ
    /// </summary>
    public class PauseMenu : MonoBehaviour
    {
        Canvas canvas;
        RectTransform root, menu;
        SettingsPanel settings;
        Button resumeButton, restartButton, settingsButton, garageButton, titleButton;
        bool waitForRelease;

        /// <summary>メニューを開いているか。</summary>
        public bool IsOpen { get; private set; }

        /// <summary>メニューの Canvas（テストで撮影するときに使う）。</summary>
        public Canvas Canvas => canvas;

        public SettingsPanel Settings => settings;

        void Start()
        {
            MenuKit.EnsureEventSystem();
            root = MenuKit.CreateCanvas(transform, "PauseCanvas", 300, out canvas);
            MenuKit.Dim(root, 0.55f);
            menu = MenuKit.CenterPanel(root, 360f, 400f);
            MenuKit.Label(menu, 0, 16, 360, 40, 26, FontStyle.Bold, TextAnchor.MiddleCenter).text = "一時停止";
            float y = 76f;
            resumeButton = MenuKit.Button(menu, 50, y, 260, 46, "続ける", Resume); y += 58f;
            restartButton = MenuKit.Button(menu, 50, y, 260, 46, "やり直す", Restart); y += 58f;
            settingsButton = MenuKit.Button(menu, 50, y, 260, 46, "設定", OpenSettings); y += 58f;
            garageButton = MenuKit.Button(menu, 50, y, 260, 46, "ガレージへ", () => LoadScene("Garage", "ガレージ")); y += 58f;
            titleButton = MenuKit.Button(menu, 50, y, 260, 46, "タイトルへ", () => LoadScene("Title", "タイトル"));
            MenuKit.LinkVertical(resumeButton, restartButton, settingsButton, garageButton, titleButton);
            if (Mocer.Story.StoryDirector.Active)
            {
                // ストーリーの途中はガレージへ行けない（序章は借りた車で走る）。「タイトルへ」を上に詰める
                ((RectTransform)titleButton.transform).anchoredPosition = ((RectTransform)garageButton.transform).anchoredPosition;
                garageButton.gameObject.SetActive(false);
                MenuKit.LinkVertical(resumeButton, restartButton, settingsButton, titleButton);
            }
            Text hint = MenuKit.Label(menu, 0, 362, 360, 24, 12, FontStyle.Normal, TextAnchor.MiddleCenter);
            hint.text = "Esc / Start で閉じる";
            hint.color = MenuKit.Grey;

            settings = SettingsPanel.Create(root);
            settings.Closed = () => { menu.gameObject.SetActive(true); MenuKit.Select(settingsButton); };
            root.gameObject.SetActive(false);
        }

        void Update()
        {
            Keyboard keys = Keyboard.current;
            Gamepad pad = Gamepad.current;
            bool toggle = (keys != null && keys.escapeKey.wasPressedThisFrame) || (pad != null && pad.startButton.wasPressedThisFrame);
            bool back = pad != null && pad.buttonEast.wasPressedThisFrame; // B(○)で一つ戻る

            if (!IsOpen)
            {
                if (toggle) Open();
                return;
            }
            // 開いたときに押していたキー（アクセルの W や ↑ など）は、メニューの上下の移動にも使われる。
            // 押しっぱなしのまま選択が勝手に動かないよう、いったん全部離すまでメニューのキー操作を止める
            if (waitForRelease && !AnyHeld(keys, pad))
            {
                waitForRelease = false;
                SetNavigation(true);
            }
            if (settings.Visible)
            {
                if (toggle || back) settings.Close();
                return;
            }
            if (toggle || back) Resume();
        }

        public void Open()
        {
            if (IsOpen || root == null) return;
            IsOpen = true;
            GamePause.Set(true);
            root.gameObject.SetActive(true);
            menu.gameObject.SetActive(true);
            restartButton.interactable = FindRestartable();
            MenuKit.Select(resumeButton);
            waitForRelease = true;
            SetNavigation(false);
        }

        static bool AnyHeld(Keyboard keys, Gamepad pad)
        {
            if (keys != null && keys.anyKey.isPressed) return true;
            if (pad != null && (pad.leftStick.ReadValue().magnitude > 0.3f || pad.dpad.ReadValue().magnitude > 0.3f
                                || pad.buttonSouth.isPressed || pad.buttonEast.isPressed)) return true;
            return false;
        }

        /// <summary>メニューのキー操作（上下の移動・決定・戻る）を受け付けるか。マウスのクリックはいつでも使える。</summary>
        static void SetNavigation(bool on)
        {
            UnityEngine.EventSystems.EventSystem es = UnityEngine.EventSystems.EventSystem.current;
            if (es != null) es.sendNavigationEvents = on;
        }

        public void Resume()
        {
            if (!IsOpen) return;
            if (settings.Visible) settings.Close();
            IsOpen = false;
            waitForRelease = false;
            SetNavigation(true);
            root.gameObject.SetActive(false);
            GamePause.Set(false);
        }

        void OpenSettings()
        {
            menu.gameObject.SetActive(false);
            settings.Show();
        }

        /// <summary>このコースでやり直せるもの（タイムアタック・バトル・レース）があるか。</summary>
        static bool FindRestartable()
        {
            return Mocer.Story.StoryDrive.Current != null
                   || FindAnyObjectByType<TougeBattle>() != null || FindAnyObjectByType<CircuitRace>() != null
                   || FindAnyObjectByType<DragRace>() != null || FindAnyObjectByType<CourseSession>() != null;
        }

        void Restart()
        {
            Resume();
            // ストーリーの走る出来事は、出来事ごと最初から（シーンを読み込み直す）
            if (Mocer.Story.StoryDrive.Current != null) { Mocer.Story.StoryDrive.Current.Restart(); return; }
            TougeBattle battle = FindAnyObjectByType<TougeBattle>();
            if (battle != null) { battle.BeginBattle(); return; }
            CircuitRace race = FindAnyObjectByType<CircuitRace>();
            if (race != null) { race.BeginRace(); return; }
            DragRace drag = FindAnyObjectByType<DragRace>();
            if (drag != null) { drag.BeginMatch(); return; }
            CourseSession session = FindAnyObjectByType<CourseSession>();
            if (session != null) session.Restart();
        }

        void LoadScene(string scene, string label)
        {
            if (!Application.CanStreamedLevelBeLoaded(scene))
            {
                GameMessages.Post($"{label}のシーンがありません（メニューの「すべてのシーンを作成」で作れます）", new Color(1f, 0.5f, 0.4f));
                return;
            }
            Resume();
            Mocer.Save.GameProfile.Save();
            SceneManager.LoadScene(scene);
        }

        void OnDestroy()
        {
            // メニューを開いたままシーンが終わっても、ゲームが止まったままにならないようにする
            if (IsOpen)
            {
                SetNavigation(true);
                GamePause.Set(false);
            }
        }
    }
}
